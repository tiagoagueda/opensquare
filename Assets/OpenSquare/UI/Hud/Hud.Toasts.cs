using System;
using OpenSquare.Core.Notifications;
using OpenSquare.Simulation;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What sits top centre under the status bar (issues #473 and #639): the "paused" banner, a state of the
    /// game that stays while it is so, and the toast layer under it (<see cref="ToastHud"/>, <see cref="Toasts"/>),
    /// which this part tells where the banner is and how to open the notifications. Part of <see cref="Hud"/>.
    /// </summary>
    public sealed partial class Hud
    {
        Action m_OpenFeed;

        /// <summary>The "paused" banner under the top bar (#639), the auto-pause's end of frame work, and the toast layer's two hooks.</summary>
        void RefreshPausedBanner()
        {
            AutoPause.Flush();
            m_OpenFeed ??= () => m_Timeline?.SetOpen(true);
            if (Toasts.OpenFeed != m_OpenFeed) Toasts.OpenFeed = m_OpenFeed;
            // Not behind the pause menu, where it showed through the title (#1995).
            bool paused = GameSpeed.Paused && m_PauseMenu == null;
            Toasts.UnderBanner = paused;
            m_PausedBanner.SetShown(paused);
            if (!paused)
            {
                return;
            }

            (bool, string) shown = (AutoPause.MayPause, AutoPause.Reason);
            if (m_BannerShown != shown)
            {
                m_BannerShown = shown;
                m_PausedBanner.text = PauseBanner.Words(shown.Item1, shown.Item2);
            }
        }
    }
}
