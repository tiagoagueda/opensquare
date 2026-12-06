namespace OpenSquare.UI
{
    public sealed partial class Hud
    {
        /// <summary>
        /// The lens box (#478). It lives in the overlay popup until the Lens slot takes it over (#456); other
        /// lanes put the legend, layer toggles and minimap in it through its API.
        /// </summary>
        LensBox m_LensBox;

        /// <summary>The HUD's lens box, made on first use.</summary>
        public LensBox LensBox => m_LensBox ??= new LensBox();
    }
}
