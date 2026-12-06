using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Runs the build dock's frame (<see cref="Hud"/>, <c>Hud.Dock.cs</c>): the tool in hand opens its tab, Tab steps
    /// through the tabs, and the categories and tabs show what is on, lit or locked (#460). On the HUD's object.
    /// </summary>
    public sealed class HudDockDriver : MonoBehaviour
    {
        Hud m_Hud;

        void Awake() => m_Hud = GetComponent<Hud>();

        void Update()
        {
            if (m_Hud != null) m_Hud.DockFrame();
        }
    }
}
