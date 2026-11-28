using System.Globalization;
using System.Text;
using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Sopromat.Project;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = Encoding.UTF8;

try
{
    return args switch
    {
        ["solve", var file, ..] => Solve(ProjectFile.Load(file)),
        ["example", var name] => Example(name, null),
        ["example", var name, var output] => Example(name, output),
        ["diagram", var file, .. var rest] => Diagram(ProjectFile.Load(file), rest),
        _ => Usage(),
    };
}
catch (Exception ex) when (ex is ModelValidationException or MechanismException or ProjectFormatException
                               or FileNotFoundException or ArgumentException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

static int Usage()
{
    Console.WriteLine("""
        Sopromat — расчёт плоских стержневых систем.

          sopromat solve <проект.sopromat.json>
              реакции, перемещения узлов, усилия по стержням для всех загружений и сочетаний
          sopromat example <beam|frame|truss> [файл]
              создать пример проекта (без файла — вывод в консоль)
          sopromat diagram <проект> --bar <id> [--case <id|имя>] [--q N|Q|M|w] [--points 21]
              точки эпюры в формате CSV (x, м; значение в кН, кН·м или мм)

        Единицы вывода: кН, кН·м, мм, мрад.
        """);
    return 2;
}

static int Example(string name, string? output)
{
    if (!Examples.All.TryGetValue(name, out var create))
        throw new ArgumentException($"Нет примера «{name}». Доступны: {string.Join(", ", Examples.All.Keys)}.");
    var json = ProjectFile.Serialize(create());
    if (output is null) Console.WriteLine(json);
    else { File.WriteAllText(output, json); Console.WriteLine($"Записано: {output}"); }
    return 0;
}

static int Solve(StructuralModel model)
{
    var result = StaticAnalysis.Run(model);
    foreach (var w in result.Warnings) Console.WriteLine($"! {w}");

    foreach (var c in result.All)
    {
        Console.WriteLine();
        Console.WriteLine($"═══ {(c.IsCombination ? "Сочетание" : "Загружение")} {c.Id}: {c.Name} ═══");

        Console.WriteLine("\nРеакции опор (глобальные оси):");
        Console.WriteLine("  Узел      Rx, кН      Ry, кН    M, кН·м");
        foreach (var r in c.Reactions)
            Console.WriteLine($"  {r.NodeId,4} {r.Rx / 1e3,11:F3} {r.Ry / 1e3,11:F3} {r.Mz / 1e3,10:F3}");

        Console.WriteLine("\nПеремещения узлов:");
        Console.WriteLine("  Узел     ux, мм     uy, мм   φ, мрад");
        foreach (var d in c.Displacements.Values)
            Console.WriteLine($"  {d.NodeId,4} {d.Ux * 1e3,10:F3} {d.Uy * 1e3,10:F3} {d.Rz * 1e3,9:F3}");

        Console.WriteLine("\nУсилия в стержнях (начало → конец), экстремумы M и прогиба по длине:");
        Console.WriteLine("  Стерж      N, кН               Q, кН              M, кН·м          M max (x, м)      M min (x, м)    |w| max, мм");
        foreach (var b in c.Bars.Values)
        {
            var s = b.Start; var e = b.End; var m = b.Extremes(Quantity.M); var w = b.Extremes(Quantity.Deflection);
            Console.WriteLine(
                $"  {b.BarId,4} {K(s.N),8} → {K(e.N),-8} {K(s.Q),8} → {K(e.Q),-8} {K(s.M),8} → {K(e.M),-8}" +
                $" {K(m.Max),8} ({m.XMax,5:F2}) {K(m.Min),8} ({m.XMin,5:F2}) {Math.Abs(w.AbsMax) * 1e3,9:F2}");
        }
    }
    return 0;
}

// Значение в кН (кН·м) с двумя знаками; −0.00 выводится как 0.00.
static string K(double v)
{
    double r = Math.Round(v / 1e3, 2);
    return (r == 0 ? 0 : r).ToString("F2");
}

static int Diagram(StructuralModel model, string[] options)
{
    string? Opt(string key)
    {
        int i = Array.IndexOf(options, key);
        return i >= 0 && i + 1 < options.Length ? options[i + 1] : null;
    }

    if (!int.TryParse(Opt("--bar"), out int barId)) throw new ArgumentException("Укажите стержень: --bar <id>.");
    var result = StaticAnalysis.Run(model);
    string? caseKey = Opt("--case");
    var lc = caseKey is null ? result.LoadCases[0]
        : result.All.FirstOrDefault(c => c.Name == caseKey || c.Id.ToString() == caseKey && !c.IsCombination)
          ?? throw new ArgumentException($"Нет загружения «{caseKey}».");
    if (!lc.Bars.TryGetValue(barId, out var bar)) throw new ArgumentException($"Нет стержня {barId}.");

    var (quantity, scale, unit) = (Opt("--q") ?? "M") switch
    {
        "N" => (Quantity.N, 1e-3, "кН"),
        "Q" => (Quantity.Q, 1e-3, "кН"),
        "M" => (Quantity.M, 1e-3, "кН·м"),
        "w" => (Quantity.Deflection, 1e3, "мм"),
        var q => throw new ArgumentException($"Неизвестная величина «{q}». Допустимо: N, Q, M, w."),
    };
    int points = int.TryParse(Opt("--points"), out int p) ? p : 21;

    Console.WriteLine($"x_m,{quantity}_{unit}");
    foreach (var pt in bar.Sample(quantity, points))
        Console.WriteLine($"{pt.X:F4},{pt.Value * scale:F4}");
    return 0;
}
