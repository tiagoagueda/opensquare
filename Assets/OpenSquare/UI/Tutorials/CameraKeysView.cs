using System;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// How to move the camera, as pictures (#1998; a step with
    /// <c>camera_keys = true</c>): the keys in force and the arrows for moving,
    /// the keys and the mouse's right button for turning, the keys and the wheel
    /// for zooming. What each does is on mouse-over.
    /// </summary>
    public static class CameraKeysView
    {
        /// <param name="keyName">What an action's key is called (<see cref="TutorialSession.KeyText"/>).</param>
        public static VisualElement Build(Func<string, string> keyName)
        {
            VisualElement Key(string id) => Cap(Ui.Raw(keyName(id), "os-keycap-text"));
            VisualElement Arrow(float degrees)
            {
                Icon arrow = new Icon("arrow-big-up").Classes("os-icon-sm");
                arrow.style.rotate = new Rotate(degrees);
                return Cap(arrow);
            }

            VisualElement move = Ui.Box("os-row", "os-camera-keys-group").With(
                Cross(Key(KeyIds.PanUp), Key(KeyIds.PanLeft), Key(KeyIds.PanDown), Key(KeyIds.PanRight)),
                Cross(Arrow(0f), Arrow(270f), Arrow(180f), Arrow(90f)));
            // TRANSLATORS: Mouse-over of a picture of the keys that move the camera. Short text: keep the translation short too
            move.tooltip = Translations.T("Move the camera");

            VisualElement turn = Ui.Box("os-row", "os-camera-keys-group").With(
                Key(KeyIds.TurnLeft), new Icon("refresh-ccw").Classes("os-icon-sm"), Key(KeyIds.TurnRight), Mouse("os-mouse-right"));
            // TRANSLATORS: Mouse-over of a picture of the keys and the mouse button that turn the camera. Short text: keep the translation short too
            turn.tooltip = Translations.T("Turn the camera, or drag with the right mouse button");

            VisualElement zoom = Ui.Box("os-row", "os-camera-keys-group").With(
                Key(KeyIds.ZoomOut), new Icon("zoom-in").Classes("os-icon-sm"), Key(KeyIds.ZoomIn), Mouse("os-mouse-wheel"));
            // TRANSLATORS: Mouse-over of a picture of the keys and the mouse wheel that zoom. Short text: keep the translation short too
            zoom.tooltip = Translations.T("Zoom, or turn the mouse wheel");

            return Ui.Box("os-row", "os-camera-keys").With(move, Ui.Box("os-col").With(turn, zoom));
        }

        /// <summary>Four keys as they lie on the keyboard: one over three.</summary>
        static VisualElement Cross(VisualElement up, VisualElement left, VisualElement down, VisualElement right) =>
            Ui.Box("os-col", "os-keycap-cross").With(Ui.Box("os-row").With(up), Ui.Box("os-row").With(left, down, right));

        static VisualElement Cap(VisualElement shown) => Ui.Box("os-keycap").With(shown);

        /// <summary>A mouse with the part to use in gold.</summary>
        static VisualElement Mouse(string part) => Ui.Box("os-mouse", part).With(Ui.Box("os-mouse-button"), Ui.Box("os-mouse-roller"));
    }
}
