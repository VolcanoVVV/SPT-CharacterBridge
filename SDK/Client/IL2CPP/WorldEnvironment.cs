using System;
using EFT.Weather;
using UnityEngine;

namespace CharacterBridge;

// One sample for the entire world, including the first-person host parts.
// Never query TOD or the weather providers on the camera hot path.
internal sealed class WorldEnvironment(Action<string> log)
{
    internal readonly SceneWeather Weather = new();
    internal WaterContact.Sample Water { get; private set; }
    WorldWater sources;
    EFT.GameWorld world;
    float next;
    int epoch;
    bool skyWarning, weatherWarning, windWarning, observed;

    internal void Reset()
    {
        if (world == null && !observed && sources == null) return;
        world = null;
        sources?.Dispose();
        sources = null;
        Water = null;
        skyWarning = weatherWarning = windWarning = observed = false;
        Weather.Clear();
        Portrait.SetSunZenith(-1);
    }

    internal void Refresh(EFT.GameWorld current, PortraitConfiguration options)
    {
        if (!current) { Reset(); return; }
        float now = Time.unscaledTime;
        if (world != current)
        {
            Reset();
            world = current;
            ++epoch;
            next = now;
            sources = new WorldWater(log);
            Water = sources.Sample;
        }
        Weather.Wind = options.RainWind;
        Weather.Movement = options.RainMovement;
        if (now < next) return;
        next = now + .25f;
        float day = -1;
        try
        {
            var sky = TOD_Sky.Instantiated ? TOD_Sky.Instance : null;
            if (sky && sky.isActiveAndEnabled && sky.Initialized)
            {
                float zenith = sky.SunZenith;
                day = LightingRig.SolarWindow(zenith);
                var scatter = day > 0 && sky.Components != null && sky.Components.DomeTransform
                    ? sky.SampleSkyColor() : Color.black;
                Portrait.SetDaySky(zenith, sky.AmbientColor, scatter);
            }
            else Portrait.SetSunZenith(-1);
        }
        catch (Exception error)
        {
            Portrait.SetSunZenith(-1);
            if (!skyWarning) log("Daylight unavailable: " + error.Message);
            skyWarning = true;
        }

        var sample = Climate.Sample(false, false, false, 0, 0, 0, 10, 0, 0, day, epoch);
        float drift = 0;
        try
        {
            var weather = WeatherController.Instance;
            var curve = weather?.WeatherCurve;
            var season = Seasons.Controller;
            var wind = curve?.Wind ?? Vector2.zero;
            // ISeasonsController no longer exposes snow depth. SnowHistory
            // integrates actual precipitation independently for each surface.
            sample = Climate.Sample(curve != null, season != null, season?.Season == ESeason.Winter,
                curve?.Rain ?? 0, curve?.Fog ?? 0, 0, curve?.Temperature ?? 10, wind.x, wind.y, day, epoch);
            if (curve != null)
            {
                try
                {
                    var controller = weather.WindController?.TryCast<WindController>();
                    if (controller) drift = controller.RainWindMultiplier;
                }
                catch (Exception error)
                {
                    if (!windWarning) log("Rain wind unavailable: " + error.Message);
                    windWarning = true;
                }
            }
        }
        catch (Exception error)
        {
            if (!weatherWarning) log("Weather unavailable: " + error.Message);
            weatherWarning = true;
        }
        var previous = Weather.Current;
        if (!observed || sample.Weather != previous.Weather || sample.Cold != previous.Cold ||
            sample.DaylightKnown != previous.DaylightKnown)
            log($"Scene climate known={sample.Weather} winter={sample.Cold} rain={sample.Rain:F3} snow={sample.Snow:F3} fog={sample.Fog:F4} daylight={sample.DaylightKnown} wind={drift:F2}");
        observed = true;
        Weather.Publish(sample, drift, now);
    }
}
