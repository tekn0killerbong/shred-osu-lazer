using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Shred.Scoring;
using osu.Game.Rulesets.Shred.UI;

internal static partial class GameplayChecks
{
    public static void RunRevision82ShredPressRows()
    {
        int checks = 0;
        void check(bool condition, string message)
        {
            if (!condition) throw new Exception("Shred press rows: " + message);
            checks++;
        }
        void setRate(IEnumerable<TestNote> notes, double rate)
        {
            foreach (var note in notes)
            {
                note.HitObject.TimingWindows.SpeedMultiplier = rate;
                foreach (var head in note.HitObject.NestedHitObjects)
                    if (head.HitWindows is ShredHitWindows windows) windows.SpeedMultiplier = rate;
            }
        }
        void sustainFrame(TestSession game)
            => typeof(ShredPlayfield).GetMethod("checkHeldSustains", hidden)!.Invoke(game.Field, null);

        foreach (bool open in new[] { false, true })
        foreach (bool longNotes in new[] { false, true })
        foreach (int anchorRow in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        {
            using var game = new TestSession(rate: rate);
            TestNote[] pair(double time, double duration = 0)
                => new[] { game.Add(time, 0, open ? 0 : 1, duration: duration), game.Add(time, 1, open ? 0 : 1, duration: duration) };
            var seed = pair(1000);
            var returned = pair(1400, longNotes ? 200 : 0);
            var pressed = pair(1800, longNotes ? 1000 * rate : 0);
            setRate(seed.Concat(returned).Concat(pressed), rate);
            int anchor = 105 + anchorRow * 9;
            int mobile = 105 + (1 - anchorRow) * 9;
            int misplaced = anchor + 1;
            string label = $"open={open}, long={longNotes}, anchor={anchorRow}, rate={rate}";

            game.Seek(900);
            if (!open) { game.Press(100); game.Press(109); }
            game.Seek(1000); game.Press(anchor); game.Press(mobile);
            check(seed.All(n => n.HeadHit), "the initial attack pays both rows: " + label);
            game.Seek(1400); game.Release(mobile);
            check(returned.All(n => !n.HeadJudged), "the return retains the release buffer: " + label);
            game.FlushPicks(); sustainFrame(game);
            check(returned.All(n => n.HeadHit), "a valid release can still play both rows with one anchor: " + label);
            if (open && longNotes)
                check(returned.All(n => n.IsHolding && n.HasSharedOpenSustain), "the return still grants shared Open LN holding: " + label);

            game.Seek(1800); foreach (var note in returned) note.CheckExpiry();
            if (longNotes)
                check(returned.All(n => n.Judged && n.Result.Type == HitResult.Great), "both return tails complete before the next attack: " + label);
            game.Press(misplaced);
            check(pressed.All(n => !n.HeadJudged),
                "enough total picks in only the anchor row cannot play a two-row chord on press: " + label);
            game.Release(misplaced); game.FlushPicks();
            check(pressed.All(n => !n.HeadJudged), "releasing an incomplete misplaced attack cannot generate a free return: " + label);
            game.Press(mobile); sustainFrame(game);
            check(pressed.All(n => n.HeadHit), "a fresh pick in the missing row completes the attack while the other row uses its held anchor: " + label);
            if (open && longNotes)
            {
                check(pressed.All(n => n.IsHolding && !n.HasSharedOpenSustain), "physical Open LN heads do not inherit the earlier return's shared permission: " + label);
                game.Seek(1800 + 300 * rate); game.Release(mobile); sustainFrame(game);
                check(pressed[anchorRow].IsHolding && pressed[1 - anchorRow].Judged && pressed[1 - anchorRow].Result.Type == HitResult.Miss,
                    "ordinary press-hit Open LNs still require their own row's contact: " + label);
            }
        }

        // A retained pick supplies row coverage, but does not waive the total
        // number of picks needed for the new physical chord attack.
        foreach (int anchorRow in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        {
            using var game = new TestSession(rate: rate);
            TestNote[] chord(double time) => new[]
            {
                game.Add(time, anchorRow, 1), game.Add(time, anchorRow, 2), game.Add(time, 1 - anchorRow, 1),
            };
            var seed = chord(1000); var returned = chord(1400); var pressed = chord(1800);
            setRate(seed.Concat(returned).Concat(pressed), rate);
            int anchor = 105 + anchorRow * 9;
            int other = 105 + (1 - anchorRow) * 9;
            game.Seek(900); game.Press(100 + anchorRow * 9); game.Press(101 + anchorRow * 9); game.Press(100 + (1 - anchorRow) * 9);
            game.Seek(1000); game.Press(anchor); game.Press(anchor + 1); game.Press(other);
            check(seed.All(n => n.HeadHit), "three-note control starts with correct ordinary row allocation");
            game.Seek(1400); game.Release(anchor + 1); game.Release(other); game.FlushPicks();
            check(returned.All(n => n.HeadHit), "three-note control returns with one held pick");
            game.Seek(1800); game.Press(other);
            check(pressed.All(n => !n.HeadJudged), "contact in both rows alone is insufficient when a three-note chord still needs another pick");
            game.Press(other + 1);
            check(pressed.All(n => n.HeadHit), "shred press uses the total pick count with contact in both rows, without requiring fresh picks in the retained row");
        }

        // Completing the physical pick phase clears its old anchor marker.
        // Late fret correction must still see the completed participant set.
        foreach (int anchorRow in new[] { 0, 1 })
        foreach (double rate in new[] { .5, 1, 2 })
        {
            using var game = new TestSession(rate: rate);
            TestNote[] pair(double time) => new[] { game.Add(time, 0, 1), game.Add(time, 1, 1) };
            var seed = pair(1000); var returned = pair(1400); var pressed = pair(1800);
            setRate(seed.Concat(returned).Concat(pressed), rate);
            int anchor = 105 + anchorRow * 9;
            int mobile = 105 + (1 - anchorRow) * 9;
            int missingFret = 100 + (1 - anchorRow) * 9;
            game.Seek(900); game.Press(100); game.Press(109);
            game.Seek(1000); game.Press(anchor); game.Press(mobile);
            check(seed.All(n => n.HeadHit), "late-fret fixture starts a complete two-row attack");
            game.Seek(1400); game.Release(mobile); game.FlushPicks();
            check(returned.All(n => n.HeadHit), "late-fret fixture returns on both rows");
            game.Seek(1600); game.Release(missingFret);
            game.Seek(1800); game.Press(mobile);
            check(pressed.All(n => !n.HeadJudged), "both row contacts cannot substitute for a missing required fret");
            game.Seek(1800 + 40 * rate); game.Press(missingFret);
            check(pressed.All(n => n.HeadHit && n.Result.Type == HitResult.Great),
                "late frets complete the already paid two-row phase without losing its retained row contact");
        }

        Console.WriteLine($"PASS v0.3.0 shred press rows: {checks} row-contact, count, return and recovery checks");
    }
}
