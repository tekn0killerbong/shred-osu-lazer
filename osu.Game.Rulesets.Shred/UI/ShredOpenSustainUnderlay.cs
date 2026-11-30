using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;

namespace osu.Game.Rulesets.Shred.UI
{
    /// <summary>Draws OPEN sustain bodies below the chronological note layer.</summary>
    public partial class ShredOpenSustainUnderlay : Container
    {
        public ShredOpenSustainUnderlay()
        {
            RelativeSizeAxes = Axes.Both;
        }

        public void DisposeProxy(Drawable proxy)
        {
            if (IsDisposed)
            {
                proxy.Dispose();
                return;
            }

            // Sources may be disposed by the framework's background disposer.
            // Container mutation belongs to this layer's update thread.
            Scheduler.Add(() => Remove(proxy, true));
        }
    }
}
