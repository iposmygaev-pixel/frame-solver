using System.Globalization;
using System.Text;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Project;

/// <summary>
/// Таблица результатов для Excel: разделитель «;», десятичная запятая (русская локаль Excel).
/// Единицы — по системе единиц проекта (длины, силы, моменты); перемещения — мм, углы — мрад.
/// </summary>
public static class ResultsCsv
{
    public static string Build(StructuralModel model, AnalysisResult result)
    {
        var sb = new StringBuilder();
        var u = UnitSystem.Of(model.Units);
        string F(double v, string fmt = "F3") => (Math.Abs(v) < 5e-9 ? 0 : v).ToString(fmt, CultureInfo.InvariantCulture).Replace('.', ',');
        void Row(params object[] cells) => sb.AppendLine(string.Join(";", cells.Select(c => c is double d ? F(d) : c?.ToString())));

        foreach (var c in result.All)
        {
            Row(c.IsCombination ? "Сочетание" : "Загружение", c.Id, c.Name);
            Row("Реакции", "Узел", $"Rx, {u.Force.Label}", $"Ry, {u.Force.Label}", $"M, {u.Moment.Label}");
            foreach (var r in c.Reactions) Row("", r.NodeId, u.Force.From(r.Rx), u.Force.From(r.Ry), u.Moment.From(r.Mz));
            Row("Перемещения", "Узел", "ux, мм", "uy, мм", "φ, мрад");
            foreach (var d in c.Displacements.Values) Row("", d.NodeId, d.Ux * 1e3, d.Uy * 1e3, d.Rz * 1e3);
            string f = u.Force.Label, mo = u.Moment.Label, l = u.Length.Label;
            Row("Усилия", "Стержень", $"L, {l}", $"N нач, {f}", $"N кон, {f}", $"Q нач, {f}", $"Q кон, {f}", $"M нач, {mo}", $"M кон, {mo}",
                $"M max, {mo}", $"x(M max), {l}", $"M min, {mo}", $"x(M min), {l}", "|w| max, мм");
            foreach (var b in c.Bars.Values)
            {
                var s = b.Start; var e = b.End; var m = b.Extremes(Quantity.M); var w = b.Extremes(Quantity.Deflection);
                Row("", b.BarId, u.Length.From(b.Length), u.Force.From(s.N), u.Force.From(e.N), u.Force.From(s.Q), u.Force.From(e.Q),
                    u.Moment.From(s.M), u.Moment.From(e.M), u.Moment.From(m.Max), u.Length.From(m.XMax), u.Moment.From(m.Min),
                    u.Length.From(m.XMin), Math.Abs(w.AbsMax) * 1e3);
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
