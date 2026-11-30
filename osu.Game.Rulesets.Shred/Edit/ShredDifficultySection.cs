using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Containers;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Setup;
namespace osu.Game.Rulesets.Shred.Edit
{
	public partial class ShredDifficultySection : SetupSection
	{
		public override LocalisableString Title => "Shred";
		[Resolved] private IEditorChangeHandler changeHandler { get; set; }
		[BackgroundDependencyLoader]
		private void load(OsuColour colours)
		{
			Beatmap.Difficulty.CircleSize = 12;
			Add(new SpriteText { Text = "2 strings — OPEN + 5 frets each", Font = FontUsage.Default.With(size: 18) });
            var accuracyText = new FillFlowContainer<OsuSpriteText>
            {
                Name = "ShredAccuracyText",
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal
            };
            foreach (var part in Scoring.ShredAccuracyDisplay.EditorParts)
            {
                var text = new OsuSpriteText { Font = OsuFont.Style.Caption1, Text = part.Text };
                if (part.Result.HasValue) text.Colour = colours.ForHitResult(part.Result.Value);
                accuracyText.Add(text);
            }
            Add(new Container
            {
                Name = "ShredAccuracySummary",
                RelativeSizeAxes = Axes.X,
                Height = 40,
                Children = new Drawable[]
                {
                    new FormControlBackground(),
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 9 },
                        Child = accuracyText
                    }
                }
            });
            var drain = new FormSliderBar<float>
            {
                Caption = "HP Drain",
                TooltipFormat = value => Scoring.ShredHealthDisplay.Format(value),
                Current = new BindableFloat(Beatmap.Difficulty.DrainRate) { MinValue = 0, MaxValue = 10, Precision = 0.1f },
                TransferValueOnCommit = true,
                TabbableContentContainer = this
            };
            Add(drain);
            drain.Current.BindValueChanged(value =>
            {
                changeHandler.BeginChange();
                Beatmap.Difficulty.DrainRate = value.NewValue;
                Beatmap.UpdateAllHitObjects();
                changeHandler.EndChange();
            });

		}
	}
}
