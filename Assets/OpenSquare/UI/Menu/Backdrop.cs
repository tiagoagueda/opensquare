using OpenSquare.Core.Setup;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The start menu's background (issue #866): the splash screen's city at its finished state, drawn by the
    /// same code (<see cref="SplashCity"/>), so the splash ends on it with no cut. It drifts slowly (the bus
    /// drives along the road, the hills move), carrying on from where the splash stopped; with reduced motion
    /// it stands still. Launches without a splash show the same city. Being drawn from the element's size,
    /// it follows a resize or any aspect ratio.
    /// </summary>
    [UxmlElement]
    public partial class Backdrop : VisualElement
    {
        readonly SplashCity m_City = new SplashCity();

        public Backdrop()
        {
            pickingMode = PickingMode.Ignore;
            m_City.AddToClassList("os-fill");
            Add(m_City);
            Paint();
            // Often enough that the drift is smooth; it only moves a few pixels a second.
            schedule.Execute(Paint).Every(16);
            RegisterCallback<AttachToPanelEvent>(_ => CityDrive.Handed += Paint);
            RegisterCallback<DetachFromPanelEvent>(_ => CityDrive.Handed -= Paint);
        }

        void Paint() => m_City.Show(SplashPlan.Seconds, CityDrive.Now(), 0f);
    }
}
