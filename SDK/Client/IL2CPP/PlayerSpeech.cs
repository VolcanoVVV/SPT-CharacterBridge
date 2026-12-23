using System;
using Dissonance.Audio.Capture;
using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace CharacterBridge;

internal sealed class PlayerSpeech
{
    readonly PortraitConfiguration options;
    readonly Action<string> log;
    readonly SceneSpeech speech;
    readonly Rig rig;
    readonly SpeechOptions config;
    Il2CppStructArray<float> native, interleaved;
    float[] buffer;
    Player speaker;
    bool running, offlineFault, voipFault, phraseFault, failed, outputFallback, reported;
    SpeechHold hold;
    AudioClip owned;
    int cursor;
    float advanced;
    long nextSample;
    SpeechSpectrum.Vowels last;

    internal PlayerSpeech(PortraitConfiguration options, Rig rig, Action<string> log)
    {
        this.options = options;
        this.rig = rig;
        this.log = log;
        config = options.Speech;
        speech = new SceneSpeech(rig.Skin, rig.P.art.role?.performance);
    }

    internal void Restore() => speech.Restore();

    void ClearAudio()
    {
        nextSample = 0;
        last = default;
        if (buffer != null) Array.Clear(buffer);
        if (native != null) native.AsSpan().Clear();
        if (interleaved != null) interleaved.AsSpan().Clear();
    }

    void ReleaseDevice()
    {
        var clip = owned;
        owned = null;
        if (ReferenceEquals(clip, null)) return;
        try { Microphone.End(null); }
        catch (Exception error) { log("Offline microphone stop: " + error.Message); }
        finally
        {
            if (clip) UnityEngine.Object.Destroy(clip);
            ClearAudio();
        }
    }

    internal void Stop()
    {
        hold = default;
        speaker = null;
        if (!running) return;
        running = false;
        try { ReleaseDevice(); }
        finally
        {
            ClearAudio();
            try { speech.Reset(); }
            catch (Exception error) { log("Speech restore failed: " + error.Message); }
        }
    }

    void UpdateDevice(Player player, bool talking)
    {
        var key = config.Offline;
        bool eligible = !talking && key.MainKey != KeyCode.None &&
            !player.IsInventoryOpened && options.Workshop?.CanSpeak == true;
        bool down = eligible && key.IsDown();
        if (!hold.Update(eligible, down, eligible && key.IsPressed()))
        {
            ReleaseDevice();
            return;
        }
        if (owned || !down) return;
        // Do not start, stop, or replace another owner's recording.
        if (Microphone.IsRecording(null) || Microphone.devices.Length == 0) return;
        owned = Microphone.Start(null, true, 1, 24000);
        cursor = 0;
        advanced = Time.realtimeSinceStartup;
    }

    void EnsureBuffers()
    {
        if (buffer != null) return;
        int length = AudioSettings.outputSampleRate > 48000 ? 2048 : 1024;
        native = new Il2CppStructArray<float>(length);
        buffer = new float[length];
    }

    SpeechSpectrum.Vowels Clip(AudioClip clip, int position)
    {
        if (!clip || position <= 0) return default;
        EnsureBuffers();
        int channels = clip.channels, length = clip.samples;
        if (channels < 1 || channels > 8 || length < buffer.Length || position > length) return default;
        int count = buffer.Length * channels;
        if (channels != 1 && (interleaved == null || interleaved.Length != count))
            interleaved = new Il2CppStructArray<float>(count);
        var source = channels == 1 ? native : interleaved;
        if (!clip.GetData(source, (position + length - buffer.Length) % length)) return default;
        var input = source.AsSpan();
        for (int i = 0; i < buffer.Length; ++i) buffer[i] = input[i * channels];
        try { return speech.Analyze(buffer, clip.frequency, config.Gain); }
        finally { input.Clear(); Array.Clear(buffer); }
    }

    SpeechSpectrum.Vowels Playing(AudioSource source)
    {
        if (!source || !source.isActiveAndEnabled || !source.isPlaying || source.mute || source.volume <= 0)
            return default;
        EnsureBuffers();
        if (!outputFallback)
        {
            try
            {
                source.GetOutputData(native, 0);
                native.AsSpan().CopyTo(buffer);
                try { return speech.Analyze(buffer, AudioSettings.outputSampleRate, config.Gain); }
                finally { native.AsSpan().Clear(); Array.Clear(buffer); }
            }
            catch (Exception error)
            {
                outputFallback = true;
                log("Voice output unavailable, using active clip: " + error.Message);
            }
        }
        // A non-looping phrase must not wrap into the clip's final syllable.
        int at = source.timeSamples;
        return !source.loop && at < buffer.Length ? default : Clip(source.clip, at);
    }

    SpeechSpectrum.Vowels OfflineVoice()
    {
        int position = Microphone.GetPosition(null);
        if (position != cursor) { cursor = position; advanced = Time.realtimeSinceStartup; }
        return Time.realtimeSinceStartup - advanced < .1f ? Clip(owned, position) : default;
    }

    SpeechSpectrum.Vowels LocalVoice(Player player)
    {
        var comms = player.DissonanceComms;
        if (!comms || !comms.isActiveAndEnabled || !comms.IsNetworkInitialized || comms.IsMuted) return default;
        // Consume only the currently transmitted local voice. Do not call
        // GetOrAddMicrophone or attach managed callbacks to the audio thread.
        var capture = comms._capture?.Microphone?.TryCast<BasicMicrophoneCapture>();
        return capture && capture.isActiveAndEnabled && capture.IsRecording
            ? Clip(capture._clip, capture._readHead) : default;
    }

    internal void Step(Player player, float dt)
    {
        if (failed || !speech.Available) return;
        try
        {
            if (!player || player.HealthController?.IsAlive != true || config.Strength <= 0 || dt <= 0 ||
                !Application.isFocused || options.Cull && !rig.Skin.isVisible)
            {
                Stop();
                return;
            }
            if (speaker != player) { Stop(); speaker = player; }
            running = true;
            bool local = player.IsYourPlayer;
            bool talking = false;
            if (local)
            {
                if (config.Voip && !voipFault || config.Offline.MainKey != KeyCode.None)
                    talking = player.VoipController?.Status?.Value == EVoipControllerStatus.Talking;
                if (!offlineFault)
                {
                    try { UpdateDevice(player, talking); }
                    catch (Exception error)
                    {
                        offlineFault = true;
                        ReleaseDevice();
                        log("Offline speech unavailable: " + error.Message);
                    }
                }
            }
            long now = Environment.TickCount64;
            if (now >= nextSample)
            {
                nextSample = now + 16;
                last = default;
                if (owned)
                {
                    try { last = OfflineVoice(); }
                    catch (Exception error)
                    {
                        offlineFault = true;
                        ReleaseDevice();
                        log("Offline sample unavailable: " + error.Message);
                    }
                }
                else if (!voipFault && config.Voip && (!local || talking))
                {
                    try { last = local ? LocalVoice(player) : Playing(player.VoipAudioSource); }
                    catch (Exception error)
                    {
                        voipFault = true;
                        log("Player voice unavailable: " + error.Message);
                    }
                }
                if (!phraseFault && config.Phrases)
                {
                    // The public SpeechSource getter rents a source, even at rest.
                    try
                    {
                        var current = player._speechSource;
                        if (current) last = SceneSpeech.Strongest(last, Playing(current.Source1));
                    }
                    catch (Exception error) { phraseFault = true; log("Player phrase unavailable: " + error.Message); }
                }
            }
            var voice = last;
            var frame = new API.Vowels { A = voice.a, I = voice.i, U = voice.u, E = voice.e, O = voice.o };
            if (API.Foundation.Voice(rig.ExtensionActor, ref frame))
                voice = new SpeechSpectrum.Vowels { a = frame.A, i = frame.I, u = frame.U, e = frame.E, o = frame.O };
            speech.Apply(voice, dt, config.Strength);
            if (!reported && voice.Sum > 0) { reported = true; log("Speech pose active " + rig.P.id); }
        }
        catch (Exception error)
        {
            failed = true;
            Stop();
            log("Speech disabled for this rig: " + error);
        }
    }
}
