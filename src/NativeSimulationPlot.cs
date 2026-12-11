using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class SimulationSeriesSwatch : MaskableGraphic
    {
        internal string Series;
        protected override void OnPopulateMesh(VertexHelper mesh) =>
            NativeSimulationPlot.DrawSwatch(mesh, rectTransform.rect, Series, color);
    }

    internal sealed class NativeSimulationPlot : MaskableGraphic, IPointerMoveHandler, IPointerExitHandler, IPointerClickHandler
    {
        internal static readonly Color BluntColor = new Color32(239, 154, 51, 255);
        internal static readonly Color ImpactColor = new Color32(176, 108, 217, 255);
        internal static readonly Color PenetrationColor = new Color32(75, 171, 235, 255);
        internal static readonly Color DeathColor = new Color32(242, 98, 91, 255);
        internal static readonly Color EarliestColor = new Color32(255, 197, 122, 255);
        internal static readonly Color LatestColor = new Color32(240, 147, 177, 255);
        static readonly Color[] ArmorPalette =
        {
            new Color32(135, 205, 79, 255), new Color32(87, 205, 171, 255),
            new Color32(206, 164, 83, 255), new Color32(145, 145, 242, 255),
            new Color32(212, 125, 150, 255), new Color32(195, 213, 106, 255),
            new Color32(136, 192, 228, 255), new Color32(247, 178, 151, 255)
        };
        internal const float Bottom = 26, Top = 55;
        internal SimulationChartData Data;
        internal SimulationChartPreferences Preferences;
        readonly Dictionary<string, Color> armorColors = new Dictionary<string, Color>(StringComparer.Ordinal);
        internal float Cell, Offset;
        internal double Hp;
        internal int Extent, Selected = -1;
        internal Action<int, PointerEventData> Hover;
        internal Action<int> Inspect;

        internal void AssignArmorColors(IReadOnlyList<SimulationArmorSeries> armor)
        {
            for (int i = 0; i < armor.Count; i++)
                armorColors.Add(armor[i].Id, i < ArmorPalette.Length ? ArmorPalette[i] : ExtraArmorColor(armor[i].Id));
        }

        static Color ExtraArmorColor(string id)
        {
            uint hash = 2166136261;
            foreach (char value in id) hash = unchecked((hash ^ value) * 16777619);
            return Color.HSVToRGB(.21f + .23f * (hash % 256) / 255f + .29f * ((hash >> 12) % 2),
                .42f + .21f * ((hash >> 8) % 5) / 4f, .84f + .13f * ((hash >> 16) % 4) / 3f);
        }

        internal float Center(int index) => (index + .5f) * Cell - Offset;
        internal float MarkerX(double shot) => (float)(shot - .5) * Cell - Offset;
        internal float HeightOf(double value) => (float)(value / Hp) * Mathf.Max(0, rectTransform.rect.height - Bottom - Top);
        internal double VisibleStack(SimulationChartShot shot) =>
            (Preferences.Visible(SimulationChartData.Blunt) ? shot.Blunt ?? 0 : 0) +
            (Preferences.Visible(SimulationChartData.Impact) ? shot.Impact ?? 0 : 0);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (Data == null || Cell <= 0 || Extent == 0) return;
            var rect = rectTransform.rect;
            float limit = rect.width;
            float y = rect.yMin + Bottom;
            float height = Mathf.Max(0, rect.height - Bottom - Top);
            float x = rect.xMin;
            int first = Math.Max(0, Mathf.FloorToInt(Offset / Cell));
            int last = Math.Min(Extent - 1, Mathf.CeilToInt((Offset + limit) / Cell));
            for (int step = 0; step <= 4; step++)
                Box(mesh, x, y + height * step / 4, limit, 1, new Color32(114, 114, 105, 78));
            if (Selected >= first && Selected <= last)
                Box(mesh, x + Center(Selected) - Cell / 2, y, Cell, height, new Color32(218, 210, 192, 16));
            for (int index = first; index <= last; index++)
            {
                var shot = Data.Shots[index];
                float width = Mathf.Min(36, Cell * .56f);
                float left = x + Center(index) - width / 2;
                float blunt = Preferences.Visible(SimulationChartData.Blunt) ? HeightOf(shot.Blunt ?? 0) : 0;
                float impact = Preferences.Visible(SimulationChartData.Impact) ? HeightOf(shot.Impact ?? 0) : 0;
                if (blunt > 0) Box(mesh, left, y, width, blunt, BluntColor);
                if (impact > 0) Box(mesh, left, y + blunt, width, impact, ImpactColor);
                if (shot.Blunt.HasValue && shot.Impact.HasValue && blunt + impact == 0 && shot.Damage == 0 &&
                    (Preferences.Visible(SimulationChartData.Blunt) || Preferences.Visible(SimulationChartData.Impact)))
                    Box(mesh, left, y, width, 1, GraphUi.Muted);
            }
            foreach (var armor in Data.Armor)
            {
                if (!Preferences.Visible(armor.Id)) continue;
                Color ink = SeriesColor(armor.Id);
                Plot(mesh, x, y, height, first, last, index => Data.Shots[index].Armor.TryGetValue(armor.Id, out var item)
                    ? (double?)item.Percent / 100 : null, armor.Initial?.Percent / 100, ink, 2, 0);
            }
            if (Preferences.Visible(SimulationChartData.Penetration))
                Plot(mesh, x, y, height, first, last, index => Data.Shots[index].Penetration / 100, null, PenetrationColor, 3, 0);
            if (Preferences.Visible(SimulationChartData.Cumulative))
                Plot(mesh, x, y, height, first, last, index => Data.Shots[index].Cumulative / Hp, 0,
                    SeriesColor(SimulationChartData.Cumulative), 2.5f, Dash(SimulationChartData.Cumulative));
            foreach (var lethal in Data.LethalMarkers)
            {
                if (!Preferences.Visible(lethal.Id)) continue;
                float marker = x + MarkerX(lethal.Shot);
                if (marker >= x && marker <= x + limit)
                    Stroke(mesh, new Vector2(marker, y), new Vector2(marker, y + height), SeriesColor(lethal.Id),
                        lethal.Id == SimulationChartData.EarliestDeath ? 3 : 2, Dash(lethal.Id));
            }
        }

        internal Color SeriesColor(string id)
        {
            switch (id)
            {
                case SimulationChartData.Blunt: return BluntColor;
                case SimulationChartData.Impact: return ImpactColor;
                case SimulationChartData.Penetration: return PenetrationColor;
                case SimulationChartData.EarliestDeath: return EarliestColor;
                case SimulationChartData.LatestDeath: return LatestColor;
                case SimulationChartData.Cumulative:
                case SimulationChartData.MeanDeath:
                case SimulationChartData.TrialDeath: return DeathColor;
                case SimulationChartData.Names: return GraphUi.Ink;
                default: return armorColors.TryGetValue(id, out var color) ? color : ExtraArmorColor(id);
            }
        }

        static float Dash(string id)
        {
            switch (id)
            {
                case SimulationChartData.Cumulative: return 9;
                case SimulationChartData.EarliestDeath: return 7;
                case SimulationChartData.LatestDeath: return 3;
                case SimulationChartData.MeanDeath:
                case SimulationChartData.TrialDeath: return 5;
                default: return 0;
            }
        }

        internal static void DrawSwatch(VertexHelper mesh, Rect rect, string id, Color ink)
        {
            mesh.Clear();
            if (id == SimulationChartData.Blunt || id == SimulationChartData.Impact)
                Box(mesh, -7, -5, 14, 10, ink);
            else if (Array.IndexOf(SimulationChartData.LethalSeries, id) >= 0)
                Stroke(mesh, new Vector2(0, rect.yMin + 4), new Vector2(0, rect.yMax - 4), ink, 2, Dash(id));
            else
                Stroke(mesh, new Vector2(rect.xMin + 3, 0), new Vector2(rect.xMax - 3, 0), ink, 2, Dash(id));
        }

        void Plot(VertexHelper mesh, float x, float y, float height, int first, int last, Func<int, double?> value,
            double? initial, Color ink, float width, float dash)
        {
            if (first == 0 && initial.HasValue && value(0) is double next)
                Stroke(mesh, new Vector2(x - Offset + 2, y + height * (float)initial.Value),
                    new Vector2(x + Center(0), y + height * (float)next), ink, width, dash);
            for (int i = first; i <= last; i++)
            {
                if (!(value(i) is double measured)) continue;
                var point = new Vector2(x + Center(i), y + height * (float)measured);
                var previous = i > 0 ? value(i - 1) : null;
                if (previous.HasValue)
                    Stroke(mesh, new Vector2(x + Center(i - 1), y + height * (float)previous.Value), point, ink, width, dash);
                Box(mesh, point.x - 1.5f, point.y - 1.5f, 3, 3, ink);
            }
        }

        static void Box(VertexHelper mesh, float left, float bottom, float width, float height, Color color) =>
            Quad(mesh, new Vector2(left, bottom), new Vector2(left + width, bottom),
                new Vector2(left + width, bottom + height), new Vector2(left, bottom + height), color);

        static void Stroke(VertexHelper mesh, Vector2 start, Vector2 end, Color color, float width, float dash)
        {
            var delta = end - start;
            float length = delta.magnitude;
            if (length < .001f) return;
            var direction = delta / length;
            var side = new Vector2(-direction.y, direction.x) * (width / 2);
            float run = dash > 0 ? dash : length;
            for (float distance = 0; distance < length; distance += run * 1.65f)
            {
                var from = start + direction * distance;
                var to = start + direction * Mathf.Min(length, distance + run);
                Quad(mesh, from + side, to + side, to - side, from - side, color);
            }
        }

        static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int i = mesh.currentVertCount;
            if (i > 64000) return;
            mesh.AddVert(a, color, Vector2.zero); mesh.AddVert(b, color, Vector2.zero);
            mesh.AddVert(c, color, Vector2.zero); mesh.AddVert(d, color, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2); mesh.AddTriangle(i, i + 2, i + 3);
        }

        int Position(PointerEventData e)
        {
            if (Cell <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, e.position,
                e.enterEventCamera, out var local) || !rectTransform.rect.Contains(local)) return -1;
            int index = Mathf.FloorToInt((local.x - rectTransform.rect.xMin + Offset) / Cell);
            return index < 0 || index >= Extent ? -1 : index;
        }

        public void OnPointerMove(PointerEventData e) => Hover?.Invoke(Position(e), e);
        public void OnPointerExit(PointerEventData e) => Hover?.Invoke(-1, e);
        public void OnPointerClick(PointerEventData e)
        {
            int index = Position(e);
            if (index >= 0 && e.button == PointerEventData.InputButton.Left) Inspect?.Invoke(index);
        }
    }
}
