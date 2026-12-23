using UnityEngine;

namespace CharacterBridge
{
    // Sample once per weather tick, advance each role's material response once.
    // Individual actor velocity and wet footprints never cross role boundaries.
    internal sealed class SceneWeather
    {
        internal static Portrait.Vision Mode(bool follow, bool thermal, bool night) =>
            !follow ? Portrait.Vision.Visible : thermal ? Portrait.Vision.Thermal :
            night ? Portrait.Vision.Night : Portrait.Vision.Visible;

        internal bool Wind = true, Movement = true;
        internal Climate Current { get; private set; }
        internal int Revision { get; private set; }
        internal float TimeStamp { get; private set; }
        Vector3 velocity;
        internal Vector3 Drift => Wind ? velocity : Vector3.zero;

        internal void Publish(Climate sample, float multiplier, float time)
        {
            Current = Portrait.WeatherSample = sample;
            velocity = new Vector3(sample.WindX, 0, sample.WindZ) * Climate.Bound(multiplier, -150, 150);
            TimeStamp = time;
            ++Revision;
        }

        internal void Clear() => Publish(default, 0, 0);

        internal struct Response
        {
            int revision, epoch;
            float wet, last;
            internal float Wet => wet;

            internal bool Step(SceneWeather source, ArtistStyle style, bool receivesWeather, out float rain)
            {
                var climate = source.Current;
                rain = climate.Rain + (receivesWeather ? 0 : climate.Snow);
                if (revision == source.Revision) return false;
                if (epoch != climate.Epoch) { wet = 0; last = source.TimeStamp; epoch = climate.Epoch; }
                float elapsed = Climate.Bound(source.TimeStamp - last, 0, .5f);
                wet = climate.Weather ? style.Advance(wet, rain, elapsed) : 0;
                last = source.TimeStamp;
                revision = source.Revision;
                return true;
            }
        }
    }
}
