using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>Series colours, in fixed order. Checked for colour-blind separation on the dark panel surface.</summary>
    public static class ChartPalette
    {
        public static readonly Color Blue = Hex(0x338ced);
        public static readonly Color Orange = Hex(0xe76624);
        public static readonly Color Aqua = Hex(0x00a888);
        public static readonly Color Yellow = Hex(0xd28e05);

        public static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    }

    /// <summary>A named line or bar series.</summary>
    public sealed class ChartSeries
    {
        public ChartSeries(string name, Color color)
        {
            Name = name;
            Color = color;
        }

        public string Name { get; }
        public Color Color { get; }
        public List<double> Values { get; } = new List<double>();
    }

    /// <summary>One cluster of bars (one per series) with its axis label and hover text.</summary>
    public sealed class BarGroup
    {
        public string Label { get; set; }
        public string Title { get; set; }
        /// <summary>Drawn lighter: the quarter in progress.</summary>
        public bool Faded { get; set; }
        public double[] Values { get; set; }
        /// <summary>Extra lines for the tooltip, such as net income.</summary>
        public List<(string name, string value)> Extra { get; } = new List<(string, string)>();
    }

    internal static class ChartParts
    {
        /// <summary>Round tick values covering [min, max], about <paramref name="count"/> intervals.</summary>
        public static List<double> Ticks(double min, double max, int count, out double lo, out double hi)
        {
            if (double.IsNaN(min) || double.IsNaN(max)) min = max = 0;
            if (max - min < 1e-9) max = min + 1;
            double raw = (max - min) / count;
            double magnitude = System.Math.Pow(10, System.Math.Floor(System.Math.Log10(raw)));
            double n = raw / magnitude;
            double step = (n <= 1 ? 1 : n <= 2 ? 2 : n <= 2.5 ? 2.5 : n <= 5 ? 5 : 10) * magnitude;
            lo = System.Math.Floor(min / step) * step;
            hi = System.Math.Ceiling(max / step) * step;
            var ticks = new List<double>();
            for (int i = 0; lo + i * step <= hi + step * 0.5; i++)
            {
                double t = lo + i * step;
                ticks.Add(System.Math.Abs(t) < step * 1e-6 ? 0 : t);
            }
            return ticks;
        }

        public static VisualElement Legend(IEnumerable<ChartSeries> series)
        {
            var row = Ui.Row("chart-legend");
            foreach (var s in series)
            {
                var item = Ui.Row("chart-legend-item");
                var swatch = Ui.Element("chart-swatch");
                swatch.style.backgroundColor = s.Color;
                item.Add(swatch);
                item.Add(Ui.Label(s.Name, "chart-legend-text"));
                row.Add(item);
            }
            return row;
        }

        /// <summary>Gridlines and y-axis labels for a value range.</summary>
        public static void Axis(VisualElement grid, VisualElement labels, List<double> ticks, double lo, double hi)
        {
            grid.Clear();
            labels.Clear();
            foreach (double t in ticks)
            {
                float pct = (float)((t - lo) / (hi - lo) * 100);
                var line = Ui.Element("chart-grid-line");
                if (t == 0) line.AddToClassList("chart-grid-line--zero");
                line.style.bottom = Length.Percent(pct);
                line.pickingMode = PickingMode.Ignore;
                grid.Add(line);

                var label = Ui.Label(Format.MoneyShort(t), "chart-axis-label");
                label.style.bottom = Length.Percent(pct);
                label.pickingMode = PickingMode.Ignore;
                labels.Add(label);
            }
        }
    }

    /// <summary>A small floating box with a title and coloured rows, shown while hovering a chart.</summary>
    internal sealed class ChartTooltip
    {
        private readonly Label _title;
        private readonly VisualElement _rows;

        public ChartTooltip()
        {
            Root = Ui.Element("chart-tooltip");
            Root.pickingMode = PickingMode.Ignore;
            _title = Ui.Label("", "chart-tooltip-title");
            _title.pickingMode = PickingMode.Ignore;
            Root.Add(_title);
            _rows = Ui.Element();
            Root.Add(_rows);
            Ui.Show(Root, false);
        }

        public VisualElement Root { get; }

        public void Show(string title, IEnumerable<(Color? color, string name, string value)> rows, float x, float chartWidth)
        {
            _title.text = title;
            _rows.Clear();
            foreach (var (color, name, value) in rows)
            {
                var row = Ui.Row("chart-tooltip-row");
                var swatch = Ui.Element("chart-swatch");
                if (color.HasValue) swatch.style.backgroundColor = color.Value;
                else swatch.style.visibility = Visibility.Hidden;
                row.Add(swatch);
                row.Add(Ui.Label(name, "chart-tooltip-name"));
                row.Add(Ui.Label(value, "chart-tooltip-value"));
                _rows.Add(row);
            }
            IgnorePointer(_rows);
            // Keep the box on the side with more room.
            if (x < chartWidth / 2)
            {
                Root.style.left = x + 12;
                Root.style.right = StyleKeyword.Auto;
            }
            else
            {
                Root.style.left = StyleKeyword.Auto;
                Root.style.right = chartWidth - x + 12;
            }
            Ui.Show(Root, true);
        }

        public void Hide() => Ui.Show(Root, false);

        /// <summary>The box must never catch the mouse, or hovering it would hide it again.</summary>
        private static void IgnorePointer(VisualElement element)
        {
            element.pickingMode = PickingMode.Ignore;
            foreach (var child in element.Children()) IgnorePointer(child);
        }
    }

    /// <summary>
    /// Grouped bar chart, one cluster per category (for example per quarter). Bars are at most 20 px wide with
    /// rounded tops and a square baseline; hovering a cluster shows its values.
    /// </summary>
    public sealed class BarChart : VisualElement
    {
        private readonly VisualElement _yLabels;
        private readonly VisualElement _plot;
        private readonly VisualElement _grid;
        private readonly VisualElement _groups;
        private readonly VisualElement _xLabels;
        private readonly ChartTooltip _tooltip = new ChartTooltip();
        private readonly List<VisualElement> _groupElements = new List<VisualElement>();
        private List<BarGroup> _data = new List<BarGroup>();
        private IReadOnlyList<ChartSeries> _series = new ChartSeries[0];

        public BarChart()
        {
            AddToClassList("chart");
            var body = Ui.Row("chart-body");
            _yLabels = Ui.Element("chart-y-labels");
            body.Add(_yLabels);
            var plotColumn = Ui.Element("chart-plot-column");
            _plot = Ui.Element("chart-plot");
            _grid = Ui.Element("chart-fill");
            _grid.pickingMode = PickingMode.Ignore;
            _groups = Ui.Row("chart-fill", "chart-groups");
            _plot.Add(_grid);
            _plot.Add(_groups);
            plotColumn.Add(_plot);
            _xLabels = Ui.Row("chart-x-labels");
            plotColumn.Add(_xLabels);
            body.Add(plotColumn);
            Add(body);
            Add(_tooltip.Root);
        }

        public void SetData(List<BarGroup> groups, IReadOnlyList<ChartSeries> series)
        {
            _data = groups;
            _series = series;
            _tooltip.Hide();

            double max = 0;
            foreach (var g in groups)
            {
                foreach (double v in g.Values) max = System.Math.Max(max, v);
            }
            var ticks = ChartParts.Ticks(0, max, 4, out double lo, out double hi);
            ChartParts.Axis(_grid, _yLabels, ticks, lo, hi);

            _groups.Clear();
            _xLabels.Clear();
            _groupElements.Clear();
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                var groupElement = Ui.Element("chart-group");
                for (int s = 0; s < series.Count && s < g.Values.Length; s++)
                {
                    var bar = Ui.Element("chart-bar");
                    bar.pickingMode = PickingMode.Ignore;
                    bar.style.backgroundColor = series[s].Color;
                    bar.style.height = Length.Percent((float)(System.Math.Max(0, g.Values[s]) / hi * 100));
                    if (g.Faded) bar.AddToClassList("chart-bar--faded");
                    groupElement.Add(bar);
                }
                int index = i;
                groupElement.RegisterCallback<PointerEnterEvent>(_ => ShowTip(index));
                groupElement.RegisterCallback<PointerLeaveEvent>(_ => HideTip(index));
                _groups.Add(groupElement);
                _groupElements.Add(groupElement);

                var label = Ui.Label(g.Label, "chart-x-label");
                if (g.Faded) label.AddToClassList("chart-x-label--faded");
                _xLabels.Add(label);
            }
        }

        private void ShowTip(int index)
        {
            if (index >= _data.Count) return;
            var g = _data[index];
            _groupElements[index].AddToClassList("chart-group--hover");
            var rows = new List<(Color?, string, string)>();
            for (int s = 0; s < _series.Count && s < g.Values.Length; s++)
            {
                rows.Add((_series[s].Color, _series[s].Name, Format.Money(g.Values[s])));
            }
            foreach (var (name, value) in g.Extra) rows.Add((null, name, value));

            float plotWidth = _plot.layout.width;
            float x = _yLabels.layout.width + plotWidth * (index + 0.5f) / System.Math.Max(1, _data.Count);
            _tooltip.Show(g.Title ?? g.Label, rows, x, layout.width);
        }

        private void HideTip(int index)
        {
            if (index < _groupElements.Count) _groupElements[index].RemoveFromClassList("chart-group--hover");
            _tooltip.Hide();
        }
    }

    /// <summary>
    /// Line chart over evenly spaced points (months). Lines are drawn as anti-aliased 2 px strips; hovering
    /// shows a crosshair, a marker on each line and the values.
    /// </summary>
    public sealed class LineChart : VisualElement
    {
        private const float LineWidth = 2f;

        private readonly VisualElement _yLabels;
        private readonly VisualElement _plot;
        private readonly VisualElement _grid;
        private readonly VisualElement _band;
        private readonly Label _bandLabel;
        private readonly VisualElement _crosshair;
        private readonly List<VisualElement> _dots = new List<VisualElement>();
        private readonly VisualElement _xLabels;
        private readonly ChartTooltip _tooltip = new ChartTooltip();
        private IReadOnlyList<ChartSeries> _series = new ChartSeries[0];
        private IReadOnlyList<string> _titles = new string[0];
        private double _lo, _hi = 1;
        private int _count;

        public LineChart()
        {
            AddToClassList("chart");
            var body = Ui.Row("chart-body");
            _yLabels = Ui.Element("chart-y-labels");
            body.Add(_yLabels);
            var plotColumn = Ui.Element("chart-plot-column");
            _plot = Ui.Element("chart-plot");
            _band = Ui.Element("chart-estimate-band");
            _band.pickingMode = PickingMode.Ignore;
            _bandLabel = Ui.Label("Estimates", "chart-estimate-label");
            _bandLabel.pickingMode = PickingMode.Ignore;
            _band.Add(_bandLabel);
            _grid = Ui.Element("chart-fill");
            _grid.pickingMode = PickingMode.Ignore;
            _crosshair = Ui.Element("chart-crosshair");
            _crosshair.pickingMode = PickingMode.Ignore;
            _plot.Add(_band);
            _plot.Add(_grid);
            _plot.Add(_crosshair);
            plotColumn.Add(_plot);
            _xLabels = Ui.Element("chart-x-labels", "chart-x-labels--line");
            plotColumn.Add(_xLabels);
            body.Add(plotColumn);
            Add(body);
            Add(_tooltip.Root);

            _plot.generateVisualContent += Draw;
            _plot.RegisterCallback<GeometryChangedEvent>(_ => _plot.MarkDirtyRepaint());
            _plot.RegisterCallback<PointerMoveEvent>(e => Hover(e.localPosition.x));
            _plot.RegisterCallback<PointerLeaveEvent>(_ => HideHover());
            HideHover();
        }

        /// <param name="xLabels">Axis label per point; null or empty strings are skipped.</param>
        /// <param name="titles">Tooltip title per point.</param>
        /// <param name="estimatedPoints">How many leading points are estimates (shaded).</param>
        public void SetData(IReadOnlyList<ChartSeries> series, IReadOnlyList<string> xLabels, IReadOnlyList<string> titles, int estimatedPoints)
        {
            _series = series;
            _titles = titles;
            _count = 0;
            double min = 0, max = 0;
            foreach (var s in series)
            {
                _count = System.Math.Max(_count, s.Values.Count);
                foreach (double v in s.Values)
                {
                    min = System.Math.Min(min, v);
                    max = System.Math.Max(max, v);
                }
            }
            var ticks = ChartParts.Ticks(min, max, 4, out _lo, out _hi);
            ChartParts.Axis(_grid, _yLabels, ticks, _lo, _hi);

            _xLabels.Clear();
            for (int i = 0; i < xLabels.Count && i < _count; i++)
            {
                if (string.IsNullOrEmpty(xLabels[i])) continue;
                var label = Ui.Label(xLabels[i], "chart-x-label", "chart-x-label--line");
                label.style.left = Length.Percent(XPercent(i));
                _xLabels.Add(label);
            }

            bool band = estimatedPoints > 1 && _count > 1;
            Ui.Show(_band, band);
            if (band) _band.style.width = Length.Percent(XPercent(estimatedPoints - 1));

            foreach (var dot in _dots) dot.RemoveFromHierarchy();
            _dots.Clear();
            foreach (var s in series)
            {
                var dot = Ui.Element("chart-dot");
                dot.pickingMode = PickingMode.Ignore;
                dot.style.backgroundColor = s.Color; // the ring in the panel colour comes from the style sheet
                _plot.Add(dot);
                _dots.Add(dot);
            }
            HideHover();
            _plot.MarkDirtyRepaint();
        }

        private float XPercent(int i) => _count <= 1 ? 0 : i * 100f / (_count - 1);

        private Vector2 Point(int i, double value, Rect rect) =>
            new Vector2(rect.width * XPercent(i) / 100f, (float)(rect.height * (1 - (value - _lo) / (_hi - _lo))));

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = _plot.contentRect;
            if (_count < 2 || rect.width <= 0 || rect.height <= 0) return;
            var points = new List<Vector2>();
            foreach (var s in _series)
            {
                points.Clear();
                for (int i = 0; i < s.Values.Count; i++) points.Add(Point(i, s.Values[i], rect));
                StrokePolyline(context, points, s.Color, LineWidth);
            }
        }

        private void Hover(float x)
        {
            Rect rect = _plot.contentRect;
            if (_count < 1 || rect.width <= 0) return;
            int index = Mathf.Clamp(Mathf.RoundToInt(x / rect.width * (_count - 1)), 0, _count - 1);
            Vector2 anchor = Point(index, 0, rect);
            _crosshair.style.left = anchor.x;
            Ui.Show(_crosshair, true);

            var rows = new List<(Color?, string, string)>();
            for (int s = 0; s < _series.Count; s++)
            {
                var series = _series[s];
                if (index >= series.Values.Count) continue;
                Vector2 p = Point(index, series.Values[index], rect);
                _dots[s].style.left = p.x - 5;
                _dots[s].style.top = p.y - 5;
                Ui.Show(_dots[s], true);
                rows.Add((series.Color, series.Name, Format.Money(series.Values[index])));
            }
            string title = index < _titles.Count ? _titles[index] : "";
            _tooltip.Show(title, rows, _yLabels.layout.width + anchor.x, layout.width);
        }

        private void HideHover()
        {
            Ui.Show(_crosshair, false);
            foreach (var dot in _dots) Ui.Show(dot, false);
            _tooltip.Hide();
        }

        /// <summary>
        /// Draws a polyline as a triangle strip with a one-pixel fade on each edge, so it looks smooth without
        /// anti-aliasing from the renderer.
        /// </summary>
        private static void StrokePolyline(MeshGenerationContext context, List<Vector2> points, Color color, float width)
        {
            int n = points.Count;
            if (n < 2) return;
            float core = Mathf.Max(0.25f, width / 2 - 0.5f);
            float edge = core + 1f;
            Color32 solid = color;
            var clear = new Color32(solid.r, solid.g, solid.b, 0);

            var vertices = new Vertex[n * 4];
            for (int i = 0; i < n; i++)
            {
                Vector2 dirIn = i > 0 ? (points[i] - points[i - 1]).normalized : (points[1] - points[0]).normalized;
                Vector2 dirOut = i < n - 1 ? (points[i + 1] - points[i]).normalized : dirIn;
                Vector2 tangent = dirIn + dirOut;
                tangent = tangent.sqrMagnitude < 1e-6f ? dirOut : tangent.normalized;
                var normal = new Vector2(-tangent.y, tangent.x);
                // Miter: widen at corners so the line keeps its thickness, but not into long spikes.
                float miter = 1f / Mathf.Max(0.35f, Vector2.Dot(normal, new Vector2(-dirOut.y, dirOut.x)));
                Vector2 p = points[i];
                vertices[i * 4 + 0] = MakeVertex(p + normal * edge * miter, clear);
                vertices[i * 4 + 1] = MakeVertex(p + normal * core * miter, solid);
                vertices[i * 4 + 2] = MakeVertex(p - normal * core * miter, solid);
                vertices[i * 4 + 3] = MakeVertex(p - normal * edge * miter, clear);
            }

            var indices = new List<ushort>((n - 1) * 18);
            for (int i = 0; i < n - 1; i++)
            {
                int a = i * 4, b = (i + 1) * 4;
                for (int strip = 0; strip < 3; strip++)
                {
                    AddTriangle(indices, vertices, a + strip, b + strip, b + strip + 1);
                    AddTriangle(indices, vertices, a + strip, b + strip + 1, a + strip + 1);
                }
            }

            MeshWriteData mesh = context.Allocate(vertices.Length, indices.Count);
            mesh.SetAllVertices(vertices);
            mesh.SetAllIndices(indices.ToArray());
        }

        private static Vertex MakeVertex(Vector2 p, Color32 tint) =>
            new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = tint };

        /// <summary>Adds a triangle wound clockwise on screen, which UI Toolkit expects.</summary>
        private static void AddTriangle(List<ushort> indices, Vertex[] v, int a, int b, int c)
        {
            Vector3 pa = v[a].position, pb = v[b].position, pc = v[c].position;
            float cross = (pb.x - pa.x) * (pc.y - pa.y) - (pb.y - pa.y) * (pc.x - pa.x);
            indices.Add((ushort)a);
            if (cross >= 0)
            {
                indices.Add((ushort)b);
                indices.Add((ushort)c);
            }
            else
            {
                indices.Add((ushort)c);
                indices.Add((ushort)b);
            }
        }
    }
}
