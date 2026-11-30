using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred.Scoring;
using osu.Game.Rulesets.Shred.UI;

internal static partial class GameplayChecks
{
    public static void RunRevision77OpenLnShred()
    {
        int checks = 0;
        void check(bool condition, string message)
        {
            if (!condition) throw new Exception("Open LN shred: " + message);
            checks++;
        }
        void sustainFrame(TestSession game)
            => typeof(ShredPlayfield).GetMethod("checkHeldSustains", hidden)!.Invoke(game.Field, null);

        // With the next Open already inside Great, the previous implementation
        // groups both simultaneous picks, but cannot return from that group
        // while one pick remains. The old tail's Great can mask this missed head.
        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        {
            using var game = new TestSession(rate: rate);
            int key = 100 + row * 9;
            double secondTime = 1000 + 80 * rate;
            var first = game.Add(1000, row, 0, duration: 80 * rate);
            var second = game.Add(secondTime, row, 0, duration: 400 * rate);
            foreach (var note in new[] { first, second })
            {
                note.HitObject.TimingWindows.SpeedMultiplier = rate;
                foreach (var head in note.HitObject.NestedHitObjects)
                    if (head.HitWindows is ShredHitWindows windows) windows.SpeedMultiplier = rate;
            }
            game.Seek(1000); game.Press(key + 5); game.Press(key + 6);
            check(first.HeadHit && !second.HeadJudged, "simultaneous Open picks hit only the first dense LN");
            game.Seek(secondTime); first.CheckExpiry(); game.Release(key + 6); game.FlushPicks(); sustainFrame(game);
            check(first.Result.Type == HitResult.Great && second.HeadHit && second.IsHolding,
                $"the dense Open return judges its own head, not only the previous tail: row={row}, rate={rate}");
            game.Seek(secondTime + 400 * rate); second.CheckExpiry();
            check(second.Result.Type == HitResult.Great, "the dense returned Open finishes successfully");
        }

        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        foreach (int preparation in new[] { 0, 1, 2, 3 })
        foreach (double offset in new[] { -80d, 0, 80 })
        {
            using var game = new TestSession(rate: rate);
            int key = 100 + row * 9;
            var first = game.Add(1000, row, 0, duration: 1000);
            var second = game.Add(2000, row, 0, duration: 1000);
            var third = game.Add(3000, row, 0, duration: 1000);
            foreach (var note in new[] { first, second, third })
            {
                note.HitObject.TimingWindows.SpeedMultiplier = rate;
                foreach (var head in note.HitObject.NestedHitObjects)
                    if (head.HitWindows is ShredHitWindows windows) windows.SpeedMultiplier = rate;
            }
            string label = $"row={row}, rate={rate}, preparation={preparation}, offset={offset}";
            if (preparation == 0) { game.Seek(500); game.Press(key + 5); }
            game.Seek(1000);
            if (preparation != 0) game.Press(key + 5);
            if (preparation == 2) game.Seek(1000 + 10 * rate);
            if (preparation == 3) game.Seek(1400);
            game.Press(key + 6);
            check(first.HeadHit && first.IsHolding, "first Open is held: " + label);

            game.Seek(2000 + offset * rate);
            game.Release(key + 6);
            check(!second.HeadJudged, "Open release retains the cancellation buffer: " + label);
            game.FlushPicks(); sustainFrame(game);
            check(second.HeadHit && second.IsHolding, "release with a retained pick starts the next Open LN: " + label);
            game.Seek(2400); first.CheckExpiry(); second.CheckExpiry(); sustainFrame(game);
            check(first.Result.Type == HitResult.Great && second.IsHolding,
                "first tail and second head stay independently successful after the release: " + label);
            game.Seek(3000); second.CheckExpiry(); game.Press(key + 6); sustainFrame(game);
            check(second.Result.Type == HitResult.Great && third.HeadHit && third.IsHolding,
                "the next physical press continues the Open LN shred: " + label);
            game.Seek(4000); third.CheckExpiry();
            check(third.Judged && third.Result.Type == HitResult.Great, "Open shred reaches the final tail without a delayed miss: " + label);
        }

        foreach (int row in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        {
            int key = 100 + row * 9;
            using (var game = new TestSession(rate: rate))
            {
                var first = game.Add(1000, row, 0, duration: 1000);
                var next = game.Add(2000, row, 0, duration: 1000);
                game.Seek(1000); game.Press(key + 5); game.Press(key + 6); game.Press(key + 7);
                game.Seek(2000); first.CheckExpiry(); game.Release(key + 7); game.FlushPicks();
                check(!next.HeadJudged, "three joined Open picks do not trigger a return while two remain held");
                game.Release(key + 6); game.FlushPicks(); sustainFrame(game);
                check(next.HeadHit && next.IsHolding, "the last mobile pick in a joined group triggers one Open return");
            }
            using (var game = new TestSession(rate: rate))
            {
                var first = game.Add(1000, row, 0, duration: 1000);
                var next = game.Add(2000, row, 0, duration: 1000);
                game.Seek(1000); game.Press(key + 5);
                game.Seek(1500); game.Press(key + 6);
                game.Seek(2000); first.CheckExpiry(); game.Release(key + 5); game.FlushPicks();
                check(!next.HeadJudged, "releasing an older anchor under a newer active pick does not create an Open return");
            }
            using (var game = new TestSession(rate: rate))
            {
                var first = game.Add(1000, row, 0, duration: 1000);
                var next = game.Add(2000, row, 0, duration: 1000);
                game.Seek(1000); game.Press(key + 5); game.Press(key + 6);
                game.Seek(2000); first.CheckExpiry(); game.Release(key + 6); game.Release(key + 5);
                game.FlushPicks(); sustainFrame(game);
                check(first.Result.Type == HitResult.Great && !next.HeadJudged,
                    "releasing all picks cancels the buffered return instead of creating a hold with no pick");
                game.Press(key + 5);
                check(next.HeadHit && next.IsHolding, "a normal pick can replace a cancelled Open return");
            }
            using (var game = new TestSession(rate: rate))
            {
                var first = game.Add(1000, row, 0, duration: 1000);
                var next = game.Add(2000, row, 0, duration: 1000);
                game.Seek(1000); game.Press(key + 5); game.Press(key + 6);
                game.Seek(1500); game.Release(key + 6); game.FlushPicks(); sustainFrame(game);
                check(first.IsHolding && !next.HeadJudged,
                    "an Open handoff before the next Great window cannot fund the next head");
                game.Seek(2000); first.CheckExpiry(); game.Field.ProcessPendingPicks();
                check(!next.HeadJudged, "a held anchor alone does not automatically attack the next Open");
            }
            using (var game = new TestSession(rate: rate))
            {
                var first = game.Add(1000, row, 0, duration: 1000);
                var wrongRow = game.Add(2000, 1 - row, 0, duration: 1000);
                game.Seek(1000); game.Press(key + 5); game.Press(key + 6);
                game.Seek(2000); first.CheckExpiry(); game.Release(key + 6); game.FlushPicks();
                check(!wrongRow.HeadJudged, "an Open return uses the corresponding pick row");
            }

            // The exact reported transition: L carries the first Open, K joins
            // for the second, then adding one more pick completes a 3-note chord.
            using (var game = new TestSession(rate: rate))
            {
                var first = game.Add(1000, row, 0, duration: 500);
                var second = game.Add(1500, row, 0, duration: 500);
                TestNote[] chord(double time) => Enumerable.Range(1, 3).Select(f => game.Add(time, row, f)).ToArray();
                var groups = new[] { 2000d, 2400, 2800 }.Select(chord).ToArray();
                int breaks = 0; game.Field.Overstrum += _ => breaks++;
                game.Seek(1000); game.Press(key + 5);
                game.Seek(1500); first.CheckExpiry(); game.Press(key + 6);
                check(first.Result.Type == HitResult.Great && second.HeadHit, "two picked Open LNs prepare held picks");
                game.Seek(1900); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret);
                game.Seek(2000); second.CheckExpiry(); game.Press(key + 7);
                check(groups[0].All(n => n.HeadHit) && second.Result.Type == HitResult.Great,
                    "adding the third pick completes a chord using the two retained Open picks");
                game.Seek(2400); game.Release(key + 6); game.Release(key + 7); game.FlushPicks();
                check(groups[1].All(n => n.HeadHit), "the promoted chord continues on a shred release");
                game.Seek(2800); game.Press(key + 6); game.Press(key + 7);
                check(groups[2].All(n => n.HeadHit) && breaks == 0, "the following shred press stays successful without overstrums");
            }
        }

        // Retained picks are a general chord-completion rule, not a special
        // case requiring a successful Open LN or a particular physical key.
        foreach (int upper in Enumerable.Range(0, 5))
        foreach (int lower in Enumerable.Range(0, 5))
        {
            if (upper + lower < 3) continue;
            int[] picks = Enumerable.Range(105, upper).Concat(Enumerable.Range(114, lower)).ToArray();
            int[] frets = Enumerable.Range(100, upper).Concat(Enumerable.Range(109, lower)).ToArray();
            foreach (int freshPick in picks)
            foreach (bool fretsAfterPick in new[] { false, true })
            {
                using var game = new TestSession();
                TestNote[] chord(double time) => Enumerable.Range(1, upper).Select(f => game.Add(time, 0, f))
                    .Concat(Enumerable.Range(1, lower).Select(f => game.Add(time, 1, f))).ToArray();
                var first = chord(1000);
                var next = chord(1400);
                var last = chord(1800);
                game.Seek(500); foreach (int pick in picks.Where(p => p != freshPick)) game.Press(pick);
                if (!fretsAfterPick) { game.Seek(900); foreach (int fret in frets) game.Press(fret); }
                game.Seek(1000); game.Press(freshPick);
                if (fretsAfterPick)
                {
                    check(first.All(n => !n.HeadJudged), "held picks cannot bypass missing chord frets");
                    game.Seek(1020); foreach (int fret in frets) game.Press(fret);
                }
                string label = $"{upper}+{lower}, fresh={freshPick}, fretsAfter={fretsAfterPick}";
                check(first.All(n => n.HeadHit), "one fresh pick completes the correct retained chord: " + label);
                int anchor = picks.First(p => p != freshPick);
                int[] mobile = picks.Where(p => p != anchor).ToArray();
                game.Seek(1400); foreach (int pick in mobile) game.Release(pick); game.FlushPicks();
                check(next.All(n => n.HeadHit), "retained chord establishes a normal full-shred return: " + label);
                game.Seek(1800); foreach (int pick in mobile) game.Press(pick);
                check(last.All(n => n.HeadHit), "retained chord establishes a normal full-shred press: " + label);
            }
        }

        foreach (int row in new[] { 0, 1 })
        {
            int key = 100 + row * 9;
            using (var game = new TestSession())
            {
                var first = Enumerable.Range(1, 3).Select(f => game.Add(1000, row, f)).ToArray();
                var second = Enumerable.Range(1, 3).Select(f => game.Add(1080, row, f)).ToArray();
                game.Seek(900); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret);
                game.Seek(1000); game.Press(key + 5); game.Press(key + 6); game.Press(key + 7);
                check(first.All(n => n.HeadHit) && second.All(n => !n.HeadJudged),
                    "simultaneous normal chord picks still consume exactly their own chord");
                game.Seek(1080); game.Release(key + 7);
                check(second.All(n => !n.HeadJudged), "normal three-pick chords still wait for the last mobile release");
                game.Release(key + 6); game.FlushPicks();
                check(second.All(n => n.HeadHit), "normal joined-pick chords retain their full shred return");
            }
            using (var game = new TestSession())
            {
                var notes = Enumerable.Range(1, 3).Select(f => game.Add(1000, row, f)).ToArray();
                game.Seek(500); game.Press(key + 5); game.Press(key + 6); game.Press(key + 7);
                game.Seek(1000); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret);
                check(notes.All(n => !n.HeadJudged), "held picks without a fresh pick cannot play regular chords as hammer-ons");
            }
            using (var game = new TestSession())
            {
                var notes = Enumerable.Range(1, 3).Select(f => game.Add(1000, row, f)).ToArray();
                game.Seek(500); game.Press(key + 5);
                game.Seek(1000); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret); game.Press(key + 6);
                check(notes.All(n => !n.HeadJudged), "one retained and one fresh pick do not satisfy a three-note chord");
            }
            using (var game = new TestSession())
            {
                var notes = Enumerable.Range(1, 3).Select(f => game.Add(1000, row, f)).ToArray();
                game.Seek(500); game.Press(105 + (1 - row) * 9); game.Press(106 + (1 - row) * 9);
                game.Seek(1000); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret); game.Press(key + 5);
                check(notes.All(n => !n.HeadJudged), "retained chord completion cannot borrow picks from the other row");
            }
            using (var game = new TestSession())
            {
                var first = Enumerable.Range(1, 3).Select(f => game.Add(1000, row, f)).ToArray();
                var dense = Enumerable.Range(1, 3).Select(f => game.Add(1040, row, f)).ToArray();
                game.Seek(500); game.Press(key + 5); game.Press(key + 6);
                game.Seek(900); foreach (int fret in Enumerable.Range(key, 3)) game.Press(fret);
                game.Seek(1000); game.Press(key + 7);
                check(first.All(n => n.HeadHit), "dense fixture starts through retained picks");
                game.Seek(1005); game.Press(key + 8);
                check(dense.All(n => !n.HeadJudged), "a surplus pick cannot spend the completed gesture on a following dense chord");
            }
        }
        Console.WriteLine($"PASS v0.3.0 Open LN shred: {checks} release, retained-chord and safety checks");
    }
}
