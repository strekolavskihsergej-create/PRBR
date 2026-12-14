using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BlackRussia
{
    /// <summary>
    /// The city map overlay (idea from np-gangmap, a gang turf map): 5×5 districts coloured by the gang that holds them,
    /// service points (job centre, ATM, shop, gang leader, flag) as lettered markers, and the hero as a red dot.
    /// Opens from the "Карта" button in the top-right corner.
    /// </summary>
    public class CityMap : MonoBehaviour
    {
        const int Side = GangSystem.Side;
        const float Cell = 148f, World = CityBuilder.Blocks * CityBuilder.Cell; // five 84 m districts per side
        GameObject panel;
        Image[] cells;
        Text[] cellText;
        RectTransform playerDot, mapArea;
        Text legend;
        Transform player;
        float nextRefresh;
        TouchUi ui;

        public static CityMap Create(TouchUi ui, Transform player)
        {
            var go = new GameObject("CityMap");
            var m = go.AddComponent<CityMap>();
            m.ui = ui;
            m.player = player;
            m.Build();
            ui.AddCornerButton("Карта", 0, m.Toggle);
            return m;
        }

        void Build()
        {
            panel = new GameObject("MapPanel", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)panel.transform;
            rt.SetParent(ui.Root, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            panel.GetComponent<Image>().color = new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, 0.92f);

            var title = TouchUi.Label(rt, "Title", new Vector2(0.5f, 1f), new Vector2(0f, -26f), 52, TextAnchor.UpperCenter, Palette.Jacket);
            title.text = "Карта города и районов";

            var area = new GameObject("Area", typeof(RectTransform));
            mapArea = (RectTransform)area.transform;
            mapArea.SetParent(rt, false);
            mapArea.anchorMin = mapArea.anchorMax = mapArea.pivot = new Vector2(0f, 0.5f);
            mapArea.anchoredPosition = new Vector2(120f, -30f);
            mapArea.sizeDelta = new Vector2(Cell * Side, Cell * Side);

            cells = new Image[GangSystem.Districts];
            cellText = new Text[GangSystem.Districts];
            for (int i = 0; i < GangSystem.Districts; i++)
            {
                int col = i % Side, row = i / Side;
                var c = new GameObject("District" + i, typeof(RectTransform), typeof(Image));
                var cr = (RectTransform)c.transform;
                cr.SetParent(mapArea, false);
                cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0f, 0f);
                cr.anchoredPosition = new Vector2(col * Cell + 3f, row * Cell + 3f);
                cr.sizeDelta = new Vector2(Cell - 6f, Cell - 6f);
                cells[i] = c.GetComponent<Image>();
                cells[i].raycastTarget = false;
                cellText[i] = TouchUi.Label(cr, "Name", new Vector2(0.5f, 1f), new Vector2(0f, -6f), 22, TextAnchor.UpperCenter, Color.white);
                ((RectTransform)cellText[i].transform).sizeDelta = new Vector2(Cell - 10f, 70f);
                // Названия длинные, клетки маленькие: текст сам ужимается, а не вылезает за край.
                cellText[i].resizeTextForBestFit = true;
                cellText[i].resizeTextMinSize = 12;
                cellText[i].resizeTextMaxSize = 22;
                cellText[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                cellText[i].verticalOverflow = VerticalWrapMode.Truncate;
            }

            legend = TouchUi.Label(rt, "Legend", new Vector2(0f, 0.5f), new Vector2(Cell * Side + 200f, 100f), 34, TextAnchor.UpperLeft, Color.white);
            ((RectTransform)legend.transform).sizeDelta = new Vector2(900f, 560f);
            legend.verticalOverflow = VerticalWrapMode.Overflow;

            var close = TouchUi.MakeButton(rt, "Close", "Закрыть", new Vector2(1f, 0f), new Vector2(-60f, 60f), new Vector2(320f, 110f), Palette.Jacket, Palette.Shadow, 44);
            close.onClick.AddListener(Toggle);

            var dot = new GameObject("Hero", typeof(RectTransform), typeof(Image));
            playerDot = (RectTransform)dot.transform;
            playerDot.SetParent(mapArea, false);
            playerDot.anchorMin = playerDot.anchorMax = new Vector2(0f, 0f);
            playerDot.pivot = new Vector2(0.5f, 0.5f);
            playerDot.sizeDelta = new Vector2(26f, 26f);
            playerDot.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var img = dot.GetComponent<Image>();
            img.color = Palette.Accent;
            img.raycastTarget = false;
            panel.SetActive(false);
            // The hero's dot is created last of the dots on purpose: markers are added below and then the dot moves to the top.
            AddMarkers();
            playerDot.SetAsLastSibling();
        }

        Vector2 ToMap(Vector3 w) => new Vector2((w.x + World * 0.5f) / World * Cell * Side, (w.z + World * 0.5f) / World * Cell * Side);

        void AddMarkers()
        {
            foreach (var p in Place.All)
            {
                if (string.IsNullOrEmpty(p.MapTag)) continue;
                var m = new GameObject("Marker " + p.Title, typeof(RectTransform), typeof(Image));
                var mr = (RectTransform)m.transform;
                mr.SetParent(mapArea, false);
                mr.anchorMin = mr.anchorMax = mr.pivot = new Vector2(0f, 0f);
                mr.anchoredPosition = ToMap(p.transform.position);
                mr.sizeDelta = new Vector2(30f, 30f);
                var img = m.GetComponent<Image>();
                img.color = Palette.Shadow;
                img.raycastTarget = false;
                var t = TouchUi.Label(mr, "Tag", new Vector2(0.5f, 0.5f), Vector2.zero, 24, TextAnchor.MiddleCenter, Color.white);
                ((RectTransform)t.transform).sizeDelta = new Vector2(30f, 30f);
                t.text = p.MapTag;
            }
        }

        public bool Open => panel != null && panel.activeSelf;

        public void Toggle()
        {
            bool show = !panel.activeSelf;
            panel.SetActive(show);
            if (show) { panel.transform.SetAsLastSibling(); Refresh(); }
        }

        void Update()
        {
            if (!Open) return;
            if (player != null) playerDot.anchoredPosition = ToMap(player.position);
            if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.5f; Refresh(); }
        }

        void Refresh()
        {
            var gs = GangSystem.Instance;
            if (gs == null) return;
            for (int i = 0; i < GangSystem.Districts; i++)
            {
                var d = gs.Turf[i];
                var col = GangSystem.ColorOf(d.Owner);
                cells[i].color = new Color(col.r, col.g, col.b, 0.85f);
                cellText[i].text = GangSystem.DistrictName[i] + "\n" + GangSystem.NameOf(d.Owner);
            }
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Банды и районы");
            for (int g = 0; g < GangSystem.Gangs; g++)
                sb.AppendLine($"{GangSystem.GangName[g]}: {gs.CountOf(g)}" + (gs.MyGang == g ? "   ← вы" : ""));
            sb.AppendLine($"Ничьи: {gs.CountOf(-1)}");
            sb.AppendLine();
            sb.AppendLine(gs.MyGang >= 0 ? $"Доход района: ₽60 в минуту на счёт." : "Вступите в банду — найдите лидера (Г).");
            sb.AppendLine();
            sb.AppendLine("Р работа · Б банк · М магазин · Г лидер банды · Ф флаг района");
            sb.AppendLine($"Счёт в банке: ₽{Bank.Balance:N0}   Наличные: ₽{Wallet.Money:N0}");
            legend.text = sb.ToString();
        }
    }
}
