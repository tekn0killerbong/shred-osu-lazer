using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Shred.Objects;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Shred.Gameplay;

namespace osu.Game.Rulesets.Shred.Replays
{
	public class ShredAutoGenerator : AutoGenerator<ShredReplayFrame>
	{
		public ShredAutoGenerator(IBeatmap beatmap) : base(beatmap) { }
		protected override void GenerateFrames()
		{
			var events = new SortedDictionary<double, List<(ShredAction action, int change)>>();
			void change(double time, ShredAction action, int amount)
			{
				if (!events.TryGetValue(time, out var list)) events[time] = list = new List<(ShredAction, int)>();
				list.Add((action, amount));
			}
			foreach (ShredHitObject note in Beatmap.HitObjects.OfType<ShredHitObject>())
			{
				if (note.IsWham)
				{
					change(note.StartTime, ShredAction.Wham, 1);
					change(Math.Max(note.StartTime + 0.01, note.EndTime - 0.01), ShredAction.Wham, -1);
					continue;
				}
				if (note.Fret > 0)
				{
					ShredAction fret = (ShredAction)(100 + note.Row * 9 + note.Fret - 1);
					change(note.StartTime - 0.02, fret, 1);
					double release = note.StartTime + 0.02;
					if (note.IsLong) release = Math.Max(note.StartTime + 0.01, note.EndTime - 0.01);
					change(release, fret, -1);
				}
			}
			var random = new Random(0x534852);
            var chords = new List<List<ShredHitObject>>();
            foreach (var row in Beatmap.HitObjects.OfType<ShredHitObject>().Where(n => !n.IsWham).GroupBy(n => n.Row))
            {
                List<ShredHitObject> current = null;
                foreach (var note in row.OrderBy(n => n.StartTime))
                {
                    // Match gameplay's tolerance for legacy integer timestamps
                    // beside editor-created fractional timestamps.
                    if (current == null || !ShredChordRules.SameChordTime(current[0].StartTime, note.StartTime))
                    {
                        current = new List<ShredHitObject>();
                        chords.Add(current);
                    }
                    current.Add(note);
                }
            }
            // One pick can carry an open sustain while the others attack notes.
            // Move that contact to the first fresh key of the next chord before
            // releasing the old key, so even four-note chords keep continuous
            // coverage and can still use every pick for their new attack.
            int[] sustainPick = { -1, -1 };
            double[] sustainUntil = new double[2];
            foreach (var chord in chords.OrderBy(c => c[0].StartTime).ThenBy(c => c[0].Row))
            {
                double startTime = chord[0].StartTime;
                int row = chord[0].Row;
                if (sustainUntil[row] <= startTime) sustainPick[row] = -1;
                bool needsPick = chord.Any(n => n.Articulation == ShredPracticeArticulation.Pick);
                bool openHammerPull = !needsPick && chord.All(n => n.Fret == 0);
                if (openHammerPull)
                {
                    // An open HP requires a real release edge, never an idle row.
                    ShredAction fret = (ShredAction)(100 + row * 9);
                    change(startTime - 0.02, fret, 1);
                    change(startTime, fret, -1);
                }
                var openSustain = chord.FirstOrDefault(n => n.IsOpenLong);
                if (!needsPick && openSustain == null) continue;

                int count = Math.Max(1, ShredChordRules.PickCount(chord.Where(n => n.Articulation == ShredPracticeArticulation.Pick)
                    .Aggregate(0, (mask, n) => mask | ShredChordRules.MaskFor(n.Fret))));
                int previousPick = sustainPick[row];
                int[] order = Enumerable.Range(0, 4).OrderBy(i => i == previousPick).ThenBy(_ => random.Next()).ToArray();
                for (int i = 0; i < count; i++)
                {
                    int index = order[i % 4];
                    ShredAction pick = (ShredAction)(105 + row * 9 + index);
                    double time = startTime + i * 0.002;
                    // Let the HP's release gesture enter the atomic chord first.
                    if (openHammerPull) time += 0.001;
                    change(time, pick, 1);
                    if (i == 0 && previousPick >= 0)
                    {
                        ShredAction previous = (ShredAction)(105 + row * 9 + previousPick);
                        change(time + 0.0005, previous, -1);
                        change(sustainUntil[row], previous, 1); // cancel its old planned release
                        change(sustainUntil[row], pick, -1);
                        sustainPick[row] = index;
                    }
                    else if (i == 0 && openSustain != null)
                    {
                        sustainPick[row] = index;
                        sustainUntil[row] = Math.Max(time + 0.01, openSustain.EndTime - 0.01);
                        change(sustainUntil[row], pick, -1);
                    }
                    else change(time + 0.001, pick, -1);
                }
            }
			var held = new Dictionary<ShredAction, int>();
			Frames.Add(new ShredReplayFrame { Time = events.Keys.DefaultIfEmpty(0).Min() - 1 });
			foreach (var item in events)
			{
				foreach (var transition in item.Value)
				{
					held.TryGetValue(transition.action, out int count);
					held[transition.action] = count + transition.change;
				}
				Frames.Add(new ShredReplayFrame { Time = item.Key, Actions = held.Where(p => p.Value > 0).Select(p => p.Key).OrderBy(a => a).ToList() });
			}
		}
	}
}
