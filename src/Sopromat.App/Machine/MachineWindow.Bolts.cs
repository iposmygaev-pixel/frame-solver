using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Media;
using Sopromat.App.Tables;
using Sopromat.Core.Machine;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Machine;

/// <summary>Модуль «Детали машин»: резьбовое соединение — группа болтов в плоскости стыка.</summary>
public sealed partial class MachineWindow
{
    internal ObservableCollection<CoordRow> BoltRows { get; } = new();
    internal BoltJointResult? BoltResult { get; private set; }

    private Control BoltsPage()
    {
        var p = new StackPanel { Spacing = 2 };
        p.Children.Add(Caption("Нагрузка на соединение"));
        var qx = Field(p, "Сдвигающая сила Qx", "0", "Н");
        var qy = Field(p, "Сдвигающая сила Qy", "8000", "Н");
        var mz = Field(p, "Момент в плоскости стыка Mz", "0", "Н·м");
        var n = Field(p, "Отрывающая сила N", "0", "Н");
        var mx = Field(p, "Отрывающий момент Mx (вокруг оси x)", "0", "Н·м");
        p.Children.Add(Caption("Болты"));
        var mode = Choice(p, "Постановка болтов", new[] { "с зазором (держит трение)", "без зазора (призонные)" });
        var cls = Choice(p, "Класс прочности", Bolts.Classes.Select(c => $"{c.Name} (σт = {c.Yield / MPa:0} МПа)").ToArray(), 4);
        var thread = Choice(p, "Резьба", Bolts.Threads.Select(t => t.Name).Prepend("подобрать").ToArray());
        var planes = Field(p, "Число плоскостей стыка i", "1");
        var friction = Field(p, "Коэффициент трения в стыке f", "0.15", "сталь 0.15…0.2");
        var slip = Field(p, "Запас от сдвига K", "1.4", "1.3…1.5");
        var ktight = Field(p, "Коэффициент затяжки Kзат", "1.5", "1.25…2; переменная нагрузка 2.5…4");
        var chi = Field(p, "Коэффициент основной нагрузки χ", "0.25", "0.2…0.3");
        var safety = Field(p, "Запас по текучести [s]", "2", "контролируемая затяжка 1.5…2.5");
        var delta = Field(p, "Призонные: толщина детали δ", "10", "мм");
        var bearing = Field(p, "Призонные: [σ]см", "200", "МПа");

        p.Children.Add(Caption("Расположение болтов (мм)"));
        var grid = GridFactory.Grid(BoltRows).Text("№", nameof(CoordRow.No), true, 36).Text("x, мм", nameof(CoordRow.X1), width: 70).Text("y, мм", nameof(CoordRow.Y1), width: 70);
        grid.MaxHeight = 220;
        void Preset(IEnumerable<(double x, double y)> pts)
        {
            BoltRows.Clear();
            foreach (var (x, y) in pts) BoltRows.Add(new CoordRow(Recalc, x, y));
            Renumber();
            Recalc();
        }
        void Renumber() { for (int i = 0; i < BoltRows.Count; i++) BoltRows[i].Renumber(i + 1); }
        p.Children.Add(new WrapPanel
        {
            Children =
            {
                Btn("4 по углам 100×100", () => Preset(new[] { (-50.0, -50.0), (50.0, -50.0), (50.0, 50.0), (-50.0, 50.0) })),
                Btn("6 в два ряда", () => Preset(new[] { (-80.0, -40.0), (0.0, -40.0), (80.0, -40.0), (-80.0, 40.0), (0.0, 40.0), (80.0, 40.0) })),
                Btn("Добавить", () => { BoltRows.Add(new CoordRow(Recalc, 0, 0)); Renumber(); Recalc(); }),
                Btn("Удалить выбранный", () => { if (grid.SelectedItem is CoordRow r) { BoltRows.Remove(r); Renumber(); Recalc(); } }),
            },
        });
        p.Children.Add(grid);

        var sketch = new LayoutSketch();
        var results = new StackPanel();
        var table = GridFactory.Grid(new List<string[]>(), readOnly: true);
        List<ReportBlock> report = new();
        p.Children.Add(Btn("Отчёт PDF…", () => _ = SaveReport("Расчёт резьбового соединения", "Группа болтов в плоскости стыка; плита жёсткая.", report)));
        Preset(new[] { (-50.0, -50.0), (50.0, -50.0), (50.0, 50.0), (-50.0, 50.0) });

        _recalcs.Add(() =>
        {
            if (_selectedTab != 0) return;
            try
            {
                var pts = BoltRows.Select(r => r.TryPoint(out var pt) ? pt : throw new FormatException("неверные координаты болта")).ToList();
                var j = new BoltJoint
                {
                    Bolts = pts.Select(pt => new BoltPosition(pt.x * mm, pt.y * mm)).ToList(),
                    Qx = V(qx), Qy = V(qy), Mz = V(mz), N = V(n), Mx = V(mx),
                    Mode = (ShearMode)mode.SelectedIndex, Planes = (int)Math.Round(V(planes)), Friction = V(friction), SlipSafety = V(slip),
                    TightFactor = V(ktight), LoadFactor = V(chi), Safety = V(safety),
                    BoltClass = Bolts.Classes[Math.Max(cls.SelectedIndex, 0)].Name,
                    Thread = thread.SelectedIndex <= 0 ? "" : Bolts.Threads[thread.SelectedIndex - 1].Name,
                    MinThickness = V(delta, mm), AllowableBearing = V(bearing, MPa),
                };
                var r = BoltResult = Bolts.Run(j);
                sketch.Points = pts;
                sketch.Center = (pts.Average(q => q.x), pts.Average(q => q.y));
                sketch.Critical = r.Worst.Index;
                sketch.InvalidateVisual();
                bool fitted = j.Mode == ShearMode.Fitted;
                var w = r.Worst;
                var lines = new List<string>
                {
                    (r.Ok ? "✓ " : "✗ ") + (r.Selected ? (r.Ok ? $"Подобрана резьба {r.Thread.Name}" : "Даже M48 не проходит — увеличьте число болтов или класс прочности")
                                                        : $"Резьба {r.Thread.Name}: " + (r.Ok ? "проходит" : "не проходит")),
                    $"Наиболее нагруженный болт № {w.Index + 1}: сдвиг {w.Shear:0} Н, отрыв {w.Axial:0} Н",
                    $"Затяжка Fзат = {w.Tightening:0} Н, расчётная сила Fрасч = {w.Design:0} Н",
                    $"σэкв = 1.3·Fрасч/A1 = {w.Stress / MPa:0.0} МПа при [σ] = {r.Allowable / MPa:0} МПа (A1 = {r.Thread.Area / 1e-6:0.0} мм², d1 = {r.Thread.D1:0.###} мм)",
                };
                if (fitted)
                {
                    lines.Add($"Срез τ = {w.ShearStress / MPa:0.0} МПа ≤ {r.AllowableShear / MPa:0} МПа; смятие σсм = {w.BearingStress / MPa:0.0} МПа ≤ {r.AllowableBearing / MPa:0} МПа");
                }
                lines.Add(r.Method);
                var rows = r.Bolts.Select(b => new[]
                {
                    (b.Index + 1).ToString(), F(pts[b.Index].x), F(pts[b.Index].y), F(b.Shear, "0"), F(b.Axial, "0"), F(b.Tightening, "0"),
                    F(b.Design, "0"), F(b.Stress / MPa), fitted ? F(b.ShearStress / MPa) : "—", fitted ? F(b.BearingStress / MPa) : "—",
                }).ToList();
                var headers = new[] { "№", "x, мм", "y, мм", "Сдвиг, Н", "Отрыв, Н", "Fзат, Н", "Fрасч, Н", "σэкв, МПа", "τ, МПа", "σсм, МПа" };
                Show(results, lines, ArrayGrid(headers, rows));
                report = new List<ReportBlock>
                {
                    new("Исходные данные", new[]
                    {
                        $"Сдвиг Qx = {V(qx):0} Н, Qy = {V(qy):0} Н, момент Mz = {V(mz):0.#} Н·м; отрыв N = {V(n):0} Н, Mx = {V(mx):0.#} Н·м.",
                        $"Болтов {pts.Count}, {(fitted ? "без зазора (призонные)" : "с зазором")}, класс прочности {j.BoltClass}, плоскостей стыка {j.Planes}, f = {j.Friction}, K = {j.SlipSafety}, Kзат = {j.TightFactor}, χ = {j.LoadFactor}, [s] = {j.Safety}.",
                    }),
                    new("Нагрузки и напряжения болтов", lines.Skip(1).ToList(), headers, null, rows),
                    new("Вывод", new[] { lines[0].TrimStart('✓', '✗', ' ') }, Bad: !r.Ok),
                };
                Status(r.Ok ? $"Резьбовое соединение: {r.Thread.Name}, класс {j.BoltClass} — проходит." : "Резьбовое соединение не проходит.", !r.Ok);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException)
            {
                Show(results, new[] { "✗ " + ex.Message });
                Status("Проверьте исходные данные: " + ex.Message, true);
            }
        });
        return Page(p, sketch, results);
    }

    /// <summary>Таблица результатов из строк.</summary>
    internal static DataGrid ArrayGrid(string[] headers, List<string[]> rows)
    {
        var g = new DataGrid
        {
            ItemsSource = rows, AutoGenerateColumns = false, IsReadOnly = true, HeadersVisibility = DataGridHeadersVisibility.Column,
            Margin = new Avalonia.Thickness(0, 6, 0, 0), MaxHeight = 320,
        };
        for (int i = 0; i < headers.Length; i++)
            g.Columns.Add(new DataGridTextColumn { Header = headers[i], Binding = new Avalonia.Data.Binding($"[{i}]"), Width = DataGridLength.Auto, MinWidth = 50 });
        return g;
    }
}
