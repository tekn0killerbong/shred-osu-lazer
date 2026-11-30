using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Screens.Edit;

namespace osu.Game.Rulesets.Shred.Edit
{
	public readonly struct ShredGridTick
	{
		public readonly double Time;
		public readonly int Divisor;
		public ShredGridTick(double time, int divisor)
		{
			Time = time;
			Divisor = divisor;
		}
	}

	// Frets and whammy share the same timing origin, subdivisions and colours.
	public static class ShredGridTicks
	{
		// Keep the colour of the last crossing, including when playback skips a
		// tick between frames. Seeking recomputes it from the new cursor position.
		public static int DivisorAt(ControlPointInfo controlPoints, int divisor, double position)
		{
			if (divisor <= 0) throw new ArgumentOutOfRangeException(nameof(divisor));
			TimingControlPoint timing = controlPoints.TimingPointAt(position);
			double step = timing.BeatLength / divisor;
			if (!double.IsFinite(step) || step <= 0 || position < timing.Time) return 1;
			int beat = Math.Max(0, (int)Math.Floor((position - timing.Time) / step + 0.000001));
			return BindableBeatDivisor.GetDivisorForBeatIndex(beat, divisor);
		}

		public static double Previous(ControlPointInfo controlPoints, int divisor, double position)
        {
            if (divisor <= 0) throw new ArgumentOutOfRangeException(nameof(divisor));
            // Include the preceding timing segment when the endpoint is a BPM change.
            double span = controlPoints.TimingPoints.Select(p => p.BeatLength / divisor)
                .Append(controlPoints.TimingPointAt(position).BeatLength / divisor).Max();
            return Enumerate(controlPoints, divisor, Math.Max(0, position - span - 1), position - 0.001)
                .Select(t => t.Time).DefaultIfEmpty(0).Max();
        }

        public static double Next(ControlPointInfo controlPoints, int divisor, double position)
		{
			if (divisor <= 0) throw new ArgumentOutOfRangeException(nameof(divisor));
			double span = controlPoints.TimingPointAt(position).BeatLength / divisor;
			foreach (ShredGridTick tick in Enumerate(controlPoints, divisor, position + 0.001, position + span + 1))
				if (tick.Time > position + 0.000001) return tick.Time;
			return position + span;
		}

        // Measure a musical distance, not a snap to a preceding grid line.
        // At a timing boundary the interval on its left uses the preceding BPM.
        public static double BeforeByBeats(ControlPointInfo controlPoints, double position, double beats)
        {
            var points = controlPoints.TimingPoints;
            if (points.Count == 0) return position - beats * controlPoints.TimingPointAt(position).BeatLength;
            int low = 0, high = points.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (points[middle].Time < position) low = middle + 1;
                else high = middle;
            }
            for (int index = Math.Max(0, low - 1); index > 0; index--)
            {
                double available = (position - points[index].Time) / points[index].BeatLength;
                if (beats <= available) return position - beats * points[index].BeatLength;
                beats -= available;
                position = points[index].Time;
            }
            return position - beats * points[0].BeatLength;
        }

		public static IEnumerable<ShredGridTick> Enumerate(ControlPointInfo controlPoints, int divisor, double start, double end)
		{
			if (divisor <= 0 || end < start) yield break;
			List<TimingControlPoint> segments = new List<TimingControlPoint> { controlPoints.TimingPointAt(start) };
			segments.AddRange(controlPoints.TimingPoints.Where(point => point.Time > start && point.Time <= end));
			for (int segment = 0; segment < segments.Count; segment++)
			{
				TimingControlPoint timing = segments[segment];
				double step = timing.BeatLength / divisor;
				if (!double.IsFinite(step) || step <= 0) continue;
				double nextTime = double.PositiveInfinity;
				if (segment + 1 < segments.Count) nextTime = segments[segment + 1].Time;
				int beat = Math.Max(0, (int)Math.Ceiling((start - timing.Time) / step - 0.000001));
				for (double time = timing.Time + beat * step; time <= end + 0.000001 && time < nextTime; time = timing.Time + ++beat * step)
				{
					if (time < 0) continue;
					yield return new ShredGridTick(Beatmaps.ShredGridTiming.Precise(time), BindableBeatDivisor.GetDivisorForBeatIndex(beat, divisor));
				}
			}
		}
	}
}
