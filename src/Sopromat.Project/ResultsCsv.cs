using System.Globalization;
using System.Text;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Project;

/// <summary>
/// Таблица результатов для Excel: разделитель «;», десятичная запятая (русская локаль Excel).
/// Единицы: кН, кН·м, мм, мрад, м.
/// </summary>
public static class ResultsCsv
{
    public static string Build(StructuralModel model, AnalysisResult result)
    {
        var sb = new StringBuilder();
        string F(double v, string fmt = "F3") => (Math.Abs(v) < 5e-9 ? 0 : v).ToString(fmt, CultureInfo.InvariantCulture).Replace('.', ',');
        void Row(params object[] cells) => sb.AppendLine(string.Join(";", cells.Select(c => c is double d ? F(d) : c?.ToString())));

        foreach (var c in result.All)
        {
            Row(c.IsCombination ? "Сочетание" : "Загружение", c.Id, c.Name);
            Row("Реакции", "Узел", "Rx, кН", "Ry, кН", "M, кН·м");
            foreach (var r in c.Reactions) Row("", r.NodeId, r.Rx / 1e3, r.Ry / 1e3, r.Mz / 1e3);
            Row("Перемещения", "Узел", "ux, мм", "uy, мм", "φ, мрад");
            foreach (var d in c.Displacements.Values) Row("", d.NodeId, d.Ux * 1e3, d.Uy * 1e3, d.Rz * 1e3);
            Row("Усилия", "Стержень", "L, м", "N нач, кН", "N кон, кН", "Q нач, кН", "Q кон, кН", "M нач, кН·м", "M кон, кН·м",
                "M max, кН·м", "x(M max), м", "M min, кН·м", "x(M min), м", "|w| max, мм");
            foreach (var b in c.Bars.Values)
            {
                var s = b.Start; var e = b.End; var m = b.Extremes(Quantity.M); var w = b.Extremes(Quantity.Deflection);
                Row("", b.BarId, b.Length, s.N / 1e3, e.N / 1e3, s.Q / 1e3, e.Q / 1e3, s.M / 1e3, e.M / 1e3,
                    m.Max / 1e3, m.XMax, m.Min / 1e3, m.XMin, Math.Abs(w.AbsMax) * 1e3);
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
