using System.Collections.ObjectModel;
using Avalonia.Controls;
using Sopromat.App.Tables;
using Sopromat.Core.Machine;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Machine;

/// <summary>Модуль «Детали машин»: сварное соединение — группа угловых швов и стыковой шов.</summary>
public sealed partial class MachineWindow
{
    internal ObservableCollection<CoordRow> WeldRows { get; } = new();
    internal WeldResult? WeldResult { get; private set; }

    private static readonly string[] Processes = { "ручная, электроды Э42, Э50", "ручная Э42А, Э50А; полуавтомат", "автоматическая под флюсом" };

    private Control WeldsPage()
    {
        var p = new StackPanel { Spacing = 2 };
        p.Children.Add(Caption("Угловые швы: нагрузка в плоскости стыка"));
        var fx = Field(p, "Сила Fx", "0", "Н");
        var fy = Field(p, "Сила Fy", "10000", "Н");
        var px = Field(p, "Точка приложения силы x", "150", "мм");
        var py = Field(p, "Точка приложения силы y", "0", "мм");
        var mz = Field(p, "Момент в плоскости Mz", "0", "Н·м");
        var process = Choice(p, "Сварка", Processes);
        var yield = Field(p, "σт основного металла", "245", "МПа (Ст3 — 245)");
        var safety = Field(p, "Запас [s]", "1.5", "1.3…1.6");

        p.Children.Add(Caption("Швы: концы (мм) и катет k (мм)"));
        var grid = GridFactory.Grid(WeldRows).Text("№", nameof(CoordRow.No), true, 36)
            .Text("x1", nameof(CoordRow.X1), width: 56).Text("y1", nameof(CoordRow.Y1), width: 56)
            .Text("x2", nameof(CoordRow.X2), width: 56).Text("y2", nameof(CoordRow.Y2), width: 56).Text("k", nameof(CoordRow.K), width: 46);
        grid.MaxHeight = 200;
        void Renumber() { for (int i = 0; i < WeldRows.Count; i++) WeldRows[i].Renumber(i + 1); }
        void Preset(IEnumerable<(double, double, double, double)> lines)
        {
            WeldRows.Clear();
            foreach (var (a, b, c, d) in lines) WeldRows.Add(new CoordRow(Recalc, a, b, c, d, 6));
            Renumber();
            Recalc();
        }
        p.Children.Add(new WrapPanel
        {
            Children =
            {
                Btn("Два фланговых 100 мм", () => Preset(new[] { (0.0, -50.0, 100.0, -50.0), (0.0, 50.0, 100.0, 50.0) })),
                Btn("Контур 100×100", () => Preset(new[] { (0.0, -50.0, 100.0, -50.0), (100.0, -50.0, 100.0, 50.0), (100.0, 50.0, 0.0, 50.0), (0.0, 50.0, 0.0, -50.0) })),
                Btn("Добавить", () => { WeldRows.Add(new CoordRow(Recalc, 0, 0, 100, 0, 6)); Renumber(); Recalc(); }),
                Btn("Удалить выбранный", () => { if (grid.SelectedItem is CoordRow r) { WeldRows.Remove(r); Renumber(); Recalc(); } }),
            },
        });
        p.Children.Add(grid);

        p.Children.Add(Caption("Стыковой шов (растяжение и изгиб в плоскости листа)"));
        var bf = Field(p, "Сила F", "0", "Н");
        var bm = Field(p, "Изгибающий момент M", "0", "Н·м");
        var bs = Field(p, "Толщина листа s", "10", "мм");
        var bl = Field(p, "Длина шва l", "100", "мм");

        var sketch = new LayoutSketch();
        var results = new StackPanel();
        List<ReportBlock> report = new();
        p.Children.Add(Btn("Отчёт PDF…", () => _ = SaveReport("Расчёт сварного соединения", "Угловые швы — на срез по биссекторному сечению 0.7·k.", report)));
        Preset(new[] { (0.0, -50.0, 100.0, -50.0), (0.0, 50.0, 100.0, 50.0) });

        _recalcs.Add(() =>
        {
            if (_selectedTab != 1) return;
            try
            {
                var raw = WeldRows.Select(r => r.TryLine(out var l) ? l : throw new FormatException("неверные координаты или катет шва")).ToList();
                var g = new WeldGroup
                {
                    Lines = raw.Select(l => new WeldLine(l.x1 * mm, l.y1 * mm, l.x2 * mm, l.y2 * mm, l.k * mm)).ToList(),
                    Fx = V(fx), Fy = V(fy), Px = V(px, mm), Py = V(py, mm), Mz = V(mz),
                    Process = (WeldProcess)Math.Max(process.SelectedIndex, 0), Yield = V(yield, MPa), Safety = V(safety),
                };
                var r = WeldResult = Welds.Run(g);
                sketch.Points = Array.Empty<(double, double)>();
                sketch.Lines = raw.Select(l => (l.x1, l.y1, l.x2, l.y2)).ToList();
                sketch.Center = (r.Cx / mm, r.Cy / mm);
                sketch.Force = (g.Fx != 0 || g.Fy != 0) ? (g.Px / mm, g.Py / mm) : null;
                sketch.CriticalPoint = (r.Critical.x / mm, r.Critical.y / mm);
                sketch.InvalidateVisual();
                var lines = new List<string>
                {
                    (r.Ok ? "✓ Угловые швы проходят" : "✗ Угловые швы не проходят — увеличьте катет или длину швов"),
                    $"τmax = {r.Tau / MPa:0.0} МПа при [τ'] = {r.Allowable / MPa:0.0} МПа ({Processes[(int)g.Process]})",
                    $"Площадь по биссектору A = {r.Area / 1e-6:0} мм², центр швов ({r.Cx / mm:0.#}; {r.Cy / mm:0.#}) мм, Ip = {r.Ip / 1e-12:0} мм⁴",
                    $"Момент относительно центра швов M = {r.Moment:0.#} Н·м; наибольшее напряжение — в точке ({r.Critical.x / mm:0.#}; {r.Critical.y / mm:0.#}) мм",
                    "τ = F/A + M·r/Ip (векторная сумма), A = Σ 0.7·k·l.",
                };
                if (V(bf) != 0 || V(bm) != 0)
                {
                    var (sigma, allow) = Welds.Butt(V(bf), V(bm), V(bs, mm), V(bl, mm), g.Process, g.Yield, g.Safety);
                    bool ok = sigma <= allow;
                    lines.Add((ok ? "✓ " : "✗ ") + $"Стыковой шов: σ = F/(s·l) + 6M/(s·l²) = {sigma / MPa:0.0} МПа при [σ'] = {allow / MPa:0.0} МПа");
                }
                var rows = raw.Select((l, i) => new[] { (i + 1).ToString(), $"({F(l.x1)}; {F(l.y1)})", $"({F(l.x2)}; {F(l.y2)})", F(l.k), F(Math.Sqrt(Math.Pow(l.x2 - l.x1, 2) + Math.Pow(l.y2 - l.y1, 2))) }).ToList();
                var headers = new[] { "№", "начало, мм", "конец, мм", "k, мм", "l, мм" };
                Show(results, lines, ArrayGrid(headers, rows));
                report = new List<ReportBlock>
                {
                    new("Исходные данные", new[]
                    {
                        $"Сила Fx = {g.Fx:0} Н, Fy = {g.Fy:0} Н в точке ({g.Px / mm:0.#}; {g.Py / mm:0.#}) мм; момент Mz = {g.Mz:0.#} Н·м.",
                        $"Сварка: {Processes[(int)g.Process]}; σт = {g.Yield / MPa:0} МПа, [s] = {g.Safety}.",
                    }, headers, null, rows),
                    new("Результаты", lines.Skip(1).ToList()),
                    new("Вывод", new[] { lines[0].TrimStart('✓', '✗', ' ') }, Bad: !r.Ok),
                };
                Status(r.Ok ? "Сварное соединение проходит." : "Сварное соединение не проходит.", !r.Ok);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException)
            {
                Show(results, new[] { "✗ " + ex.Message });
                Status("Проверьте исходные данные: " + ex.Message, true);
            }
        });
        return Page(p, sketch, results);
    }
}
