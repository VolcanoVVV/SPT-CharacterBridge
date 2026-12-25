using System;
using UnityEngine;

namespace CharacterBridge
{
    // A fresh key edge is required after focus loss, a menu, VOIP or a
    // visibility change. A held key must never silently restart recording.
    internal struct SpeechHold
    {
        bool active;
        internal bool Update(bool eligible, bool down, bool held)
        {
            active = eligible && held && (active || down);
            return active;
        }
    }

    // Keep analysis buffers and morph ownership private to the actor.
    // Restore runs before PMX, Apply after the authored pose for this frame.
    internal sealed class SceneSpeech
    {
        readonly SpeechPose pose;
        readonly SpeechSpectrum spectrum = new SpeechSpectrum();
        internal bool Available => pose.Available;
        internal float Contribution => pose.Contribution;
        internal SceneSpeech(SkinnedMeshRenderer skin, PmxPerformance data)
        {
            pose = new SpeechPose(skin, new FacePose(skin.sharedMesh, data), data);
        }
        internal SpeechSpectrum.Vowels Analyze(float[] pcm, int hz, float gain) =>
            spectrum.Analyze(pcm, pcm.Length, hz, gain);
        internal static SpeechSpectrum.Vowels Strongest(SpeechSpectrum.Vowels current, SpeechSpectrum.Vowels phrase) =>
            phrase.Sum > current.Sum ? phrase : current;
        internal void Restore() => pose.Restore();
        internal void Apply(SpeechSpectrum.Vowels voice, float dt, float strength) => pose.Apply(voice, dt, strength);
        internal void Reset()
        {
            pose.Reset();
            spectrum.Clear();
        }
    }
}
