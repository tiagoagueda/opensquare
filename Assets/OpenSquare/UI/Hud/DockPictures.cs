using System;
using OpenSquare.Presentation.Thumbnails;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The pictures on the build dock's tiles, categories and tabs (issues
    /// #460, #466, #467, #468). A tile shows, best first: the asset's own
    /// picture when it places a package asset (<see cref="ThumbnailService"/>);
    /// the rendered picture of its tool (a road or track preset, a zone,
    /// <c>PictureSources</c>); its Lucide icon while neither is ready, or
    /// when there is none. The element keeps its <see cref="Icon"/>; a picture
    /// that arrives later covers it (<c>.os-dock-pictured</c>).
    /// </summary>
    public static class DockPictures
    {
        sealed class Shown
        {
            public int Rank = int.MaxValue;
        }

        /// <summary>The picture of a tool's tile: the asset's (<paramref name="assetId"/>, may be null), else the tool's.</summary>
        public static void OfTool(VisualElement holder, string toolId, string assetId = null)
        {
            var shown = new Shown();
            VisualElement picture = Layer(holder);
            if (!string.IsNullOrEmpty(assetId)) FromAsset(holder, picture, shown, assetId, 0);
            if (!string.IsNullOrEmpty(toolId)) FromSources(holder, picture, shown, Core.Pictures.PictureIds.Tool(toolId), 1);
        }

        /// <summary>The picture of a dock category or tab: <c>dock:roads</c>, <c>dock:transport/rail</c>.</summary>
        public static void OfDock(VisualElement holder, string category, string tab = null)
        {
            if (string.IsNullOrEmpty(category)) return;
            FromSources(holder, Layer(holder), new Shown(), "dock:" + category + (tab != null ? "/" + tab : string.Empty), 0);
        }

        static VisualElement Layer(VisualElement holder)
        {
            var picture = new VisualElement { pickingMode = PickingMode.Ignore };
            picture.AddToClassList("os-dock-picture");
            holder.Add(picture);
            return picture;
        }

        static void Put(VisualElement holder, VisualElement picture, Shown shown, Texture2D texture, int rank)
        {
            if (texture == null || rank > shown.Rank) return;
            shown.Rank = rank;
            picture.style.backgroundImage = new StyleBackground(texture);
            holder.AddToClassList("os-dock-pictured");
        }

        static void FromAsset(VisualElement holder, VisualElement picture, Shown shown, string assetId, int rank)
        {
            Action<Texture2D> ready = texture => Put(holder, picture, shown, texture, rank);
            Texture2D now = ThumbnailService.Request(assetId, ready);
            if (now != null && now != ThumbnailService.Placeholder)
            {
                ThumbnailService.Cancel(assetId, ready);
                Put(holder, picture, shown, now, rank);
                return;
            }

            // A tray rebuilt before the picture came wants no call.
            picture.RegisterCallback<DetachFromPanelEvent>(_ => ThumbnailService.Cancel(assetId, ready));
        }

        static void FromSources(VisualElement holder, VisualElement picture, Shown shown, string id, int rank)
        {
            Action<Texture2D> ready = texture => Put(holder, picture, shown, texture, rank);
            // Ready: shown now; Pending: the icon until `ready` is called; UseIcon: the icon stays.
            string answer = PictureSources.Ask(id, ready, out Texture2D now).ToString();
            if (answer == "Ready") Put(holder, picture, shown, now, rank);
        }
    }
}
