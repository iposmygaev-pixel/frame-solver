using Sopromat.App.Editor;
using Sopromat.App.Tables;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>
/// Главное окно: окна параметров объектов. Объект ставится на схему со значениями по умолчанию;
/// изменить — двойной щелчок по объекту в дереве слева или на схеме, Enter в дереве, «Изменить…» в свойствах.
/// </summary>
public partial class MainWindow
{
    /// <summary>Ключи объектов в дереве «Ход работы».</summary>
    internal static class ObjectKey
    {
        public const string Node = "node:", Bar = "bar:", Support = "support:", Section = "section:", Material = "material:", Load = "load:";
        public static string Of(Selection s) => s switch
        {
            Selection.NodeSel n => Node + n.Id,
            Selection.BarSel b => Bar + b.Id,
            Selection.LoadSel l => $"{Load}{l.CaseId}/{l.Index}",
            _ => "",
        };
    }

    private static readonly string[] SupportKinds = { "нет", "шарнирно-неподвижная", "шарнирно-подвижная", "заделка", "скользящая заделка" };
    private static readonly string[] LoadDirections = { "по Y глобальной", "по X глобальной", "по y местной (поперёк стержня)", "по x местной (вдоль стержня)" };
    private static readonly LoadDirection[] LoadDirectionValues = { LoadDirection.GlobalY, LoadDirection.GlobalX, LoadDirection.LocalY, LoadDirection.LocalX };

    private static string N(double v, double scale = 1) => (v / scale).ToString("0.######", Culture);
    private static Dialogs.FormField Fld(string label, string value) => new(label, value);

    /// <summary>Разобрать числа формы; при ошибке — сообщение с названием поля.</summary>
    private bool Parse(Dialogs.FormResult r, Dialogs.FormField[] fields, out double[] v, params int[] optional)
    {
        v = new double[fields.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            if (optional.Contains(i) && string.IsNullOrWhiteSpace(r.Values[i])) { v[i] = double.NaN; continue; }
            if (!TryParse(r.Values[i], out v[i])) { ShowMessage($"Неверное значение «{fields[i].Label}»: {r.Values[i]}", error: true); return false; }
        }
        return true;
    }

    /// <summary>Открыть окно параметров для выделенного объекта.</summary>
    internal Task EditSelection(Selection s) => EditObject(ObjectKey.Of(s));

    internal async Task EditObject(string key)
    {
        static int Id(string k, string prefix) => int.TryParse(k[prefix.Length..], out int id) ? id : -1;
        if (key.StartsWith(ObjectKey.Node)) await EditNode(Id(key, ObjectKey.Node));
        else if (key.StartsWith(ObjectKey.Support)) await EditNode(Id(key, ObjectKey.Support));
        else if (key.StartsWith(ObjectKey.Bar)) await EditBar(Id(key, ObjectKey.Bar));
        else if (key.StartsWith(ObjectKey.Section)) await EditSection(Id(key, ObjectKey.Section));
        else if (key.StartsWith(ObjectKey.Material)) await EditMaterial(Id(key, ObjectKey.Material));
        else if (key.StartsWith(PanelKey.CasePrefix)) await EditCase(Id(key, PanelKey.CasePrefix));
        else if (key.StartsWith(PanelKey.ComboPrefix)) await EditCombo(Id(key, PanelKey.ComboPrefix));
        else if (key.StartsWith(ObjectKey.Load))
        {
            var parts = key[ObjectKey.Load.Length..].Split('/');
            if (parts.Length == 2 && int.TryParse(parts[0], out int c) && int.TryParse(parts[1], out int i)) await EditLoad(c, i);
        }
    }

    // ---- Узел и его опора ----

    private async Task EditNode(int id)
    {
        if (!_doc.Index.Nodes.TryGetValue(id, out var node)) return;
        var sup = _doc.Index.SupportsByNode.GetValueOrDefault(id);
        string kindName = sup is null ? SupportKinds[0] : SupportRow.KindName(sup);
        int kind = Array.FindIndex(SupportKinds, k => string.Equals(k, kindName, StringComparison.OrdinalIgnoreCase));
        var kinds = SupportKinds.ToList();
        if (kind < 0) { kinds.Add("особая (связи — в таблице опор)"); kind = kinds.Count - 1; }
        var fields = new[]
        {
            Fld($"X, {L.Label}", N(node.X, L.Si)), Fld($"Y, {L.Label}", N(node.Y, L.Si)),
            Fld("Угол опоры, °", N(sup?.Angle ?? 0)),
            Fld($"Пружина kx, {Ks.Label} (0 — нет)", N(sup?.SpringX ?? 0, Ks.Si)), Fld($"Пружина ky, {Ks.Label}", N(sup?.SpringY ?? 0, Ks.Si)),
            Fld($"Пружина kφ, {Kr.Label}", N(sup?.SpringRz ?? 0, Kr.Si)),
        };
        var r = await Dialogs.Form(this, $"Узел {id}", "Координаты узла и его опора. Угол поворачивает опору (наклонная поверхность).",
            fields, new[] { new Dialogs.FormChoice("Опора", kinds.ToArray(), kind) });
        if (r is null || !Parse(r, fields, out var v)) return;
        if (_doc.Model.Nodes.Any(n => n.Id != id && Math.Abs(n.X - v[0] * L.Si) < 1e-9 && Math.Abs(n.Y - v[1] * L.Si) < 1e-9))
        {
            ShowMessage("В этой точке уже есть узел.", error: true);
            return;
        }
        int choice = r.Choices[0];
        _doc.Edit(m =>
        {
            var n = m.Nodes.First(x => x.Id == id);
            n.X = v[0] * L.Si; n.Y = v[1] * L.Si;
            if (choice == 0) m.RemoveSupport(id);
            else if (choice < SupportKinds.Length) m.SetSupport(ToolSettings.MakeSupport((SupportKind)(choice - 1), id, v[2]));
            if (m.Supports.FirstOrDefault(s => s.NodeId == id) is { } s0)
            {
                s0.Angle = v[2]; s0.SpringX = v[3] * Ks.Si; s0.SpringY = v[4] * Ks.Si; s0.SpringRz = v[5] * Kr.Si;
            }
        });
    }

    // ---- Стержень ----

    private async Task EditBar(int id)
    {
        if (!_doc.Index.Bars.TryGetValue(id, out var bar)) return;
        var m0 = _doc.Model;
        var fields = new[]
        {
            Fld("Начальный узел", bar.StartNodeId.ToString()), Fld("Конечный узел", bar.EndNodeId.ToString()),
            Fld("Коэффициент приведения длины μ", N(bar.BucklingFactor)),
        };
        var choices = new[]
        {
            new Dialogs.FormChoice("Сечение", m0.Sections.Select(s => $"{s.Id}: {s.Name}").ToArray(), Math.Max(0, m0.Sections.FindIndex(s => s.Id == bar.SectionId))),
            new Dialogs.FormChoice("Материал", m0.Materials.Select(s => $"{s.Id}: {s.Name}").ToArray(), Math.Max(0, m0.Materials.FindIndex(s => s.Id == bar.MaterialId))),
        };
        var checks = new[] { new Dialogs.FormCheck("Шарнир в начале", bar.StartHinge), new Dialogs.FormCheck("Шарнир в конце", bar.EndHinge) };
        var r = await Dialogs.Form(this, $"Стержень {id}", $"L = {Short(L.From(_doc.Index.Length(bar)))} {L.Label}.", fields, choices, checks);
        if (r is null || !Parse(r, fields, out var v)) return;
        int a = (int)v[0], b = (int)v[1];
        if (!_doc.Index.Nodes.ContainsKey(a) || !_doc.Index.Nodes.ContainsKey(b) || a == b)
        {
            ShowMessage("Узлы стержня должны существовать и различаться.", error: true);
            return;
        }
        if (!(v[2] > 0)) { ShowMessage("μ должен быть положительным.", error: true); return; }
        int sec = m0.Sections[Math.Max(0, r.Choices[0])].Id, mat = m0.Materials[Math.Max(0, r.Choices[1])].Id;
        _doc.Edit(m =>
        {
            var x = m.Bars.First(q => q.Id == id);
            x.StartNodeId = a; x.EndNodeId = b; x.BucklingFactor = v[2]; x.SectionId = sec; x.MaterialId = mat;
            x.StartHinge = r.Checks[0]; x.EndHinge = r.Checks[1];
        });
    }

    // ---- Сечение и материал ----

    private async Task EditSection(int id)
    {
        if (!_doc.Index.Sections.TryGetValue(id, out var s)) return;
        var fields = new[]
        {
            Fld("Название", s.Name), Fld($"Площадь A, {Ar.Label}", N(s.A, Ar.Si)), Fld($"Момент инерции I, {In.Label}", N(s.I, In.Si)),
            Fld($"Момент сопротивления W, {Wm.Label}", N(s.W, Wm.Si)), Fld($"Imin, {In.Label} (пусто — равен I)", s.IMin > 0 ? N(s.IMin, In.Si) : ""),
        };
        var r = await Dialogs.Form(this, $"Сечение {id}", $"Стержней с этим сечением: {_doc.Model.Bars.Count(b => b.SectionId == id)}.", fields);
        if (r is null) return;
        var numeric = fields.Skip(1).ToArray();
        var rr = r with { Values = r.Values.Skip(1).ToArray() };
        if (!Parse(rr, numeric, out var v, 3)) return;
        _doc.Edit(m =>
        {
            var x = m.Sections.First(q => q.Id == id);
            x.Name = r.Values[0].Trim(); x.A = v[0] * Ar.Si; x.I = v[1] * In.Si; x.W = v[2] * Wm.Si; x.IMin = double.IsNaN(v[3]) ? 0 : v[3] * In.Si;
        });
    }

    private async Task EditMaterial(int id)
    {
        if (!_doc.Index.Materials.TryGetValue(id, out var mt)) return;
        var fields = new[]
        {
            Fld("Название", mt.Name), Fld("E, МПа", N(mt.E, MPa)), Fld("σт, МПа", N(mt.YieldStrength, MPa)), Fld("σв, МПа", N(mt.UltimateStrength, MPa)),
            Fld("Плотность ρ, кг/м³", N(mt.Density)), Fld("σпц, МПа (пусто — 0.8·σт)", mt.ProportionalLimit > 0 ? N(mt.ProportionalLimit, MPa) : ""),
            Fld("α·10⁶, 1/°C", N(mt.ThermalExpansion, 1e-6)),
        };
        var r = await Dialogs.Form(this, $"Материал {id}", $"Стержней из этого материала: {_doc.Model.Bars.Count(b => b.MaterialId == id)}.", fields);
        if (r is null) return;
        var numeric = fields.Skip(1).ToArray();
        if (!Parse(r with { Values = r.Values.Skip(1).ToArray() }, numeric, out var v, 4)) return;
        _doc.Edit(m =>
        {
            var x = m.Materials.First(q => q.Id == id);
            x.Name = r.Values[0].Trim(); x.E = v[0] * MPa; x.YieldStrength = v[1] * MPa; x.UltimateStrength = v[2] * MPa;
            x.Density = v[3]; x.ProportionalLimit = double.IsNaN(v[4]) ? 0 : v[4] * MPa; x.ThermalExpansion = v[5] * 1e-6;
        });
    }

    // ---- Загружение и сочетание ----

    private async Task EditCase(int id)
    {
        if (!_doc.Index.LoadCases.TryGetValue(id, out var lc)) return;
        var r = await Dialogs.Form(this, $"Загружение {id}", $"Нагрузок: {lc.Loads.Count}. Нагрузки — дочерние пункты этого загружения в дереве.",
            new[] { Fld("Название", lc.Name) }, checks: new[] { new Dialogs.FormCheck("Собственный вес стержней (ρ·g·A)", lc.SelfWeight) });
        if (r is null) return;
        _doc.Edit(m => { var c = m.LoadCases.First(q => q.Id == id); c.Name = r.Values[0].Trim(); c.SelfWeight = r.Checks[0]; });
    }

    private async Task EditCombo(int id)
    {
        if (!_doc.Index.Combinations.TryGetValue(id, out var c)) return;
        string formula = string.Join(" + ", c.Terms.Select(t => $"{t.Factor.ToString("0.###", Culture)}*{t.LoadCaseId}"));
        var cases = string.Join(", ", _doc.Model.LoadCases.Select(l => $"{l.Id} — {l.Name}"));
        var r = await Dialogs.Form(this, $"Сочетание {id}", $"Формула: коэффициент * номер загружения через «+», например 1.1*1 + 1.2*2. Загружения: {cases}.",
            new[] { Fld("Название", c.Name), Fld("Формула", formula) });
        if (r is null) return;
        var terms = CombinationRow.ParseFormula(r.Values[1]);
        if (terms is null || terms.Any(t => !_doc.Index.LoadCases.ContainsKey(t.LoadCaseId)))
        {
            ShowMessage("Неверная формула сочетания или несуществующее загружение.", error: true);
            return;
        }
        _doc.Edit(m => { var x = m.Combinations.First(q => q.Id == id); x.Name = r.Values[0].Trim(); x.Terms = terms; });
    }

    // ---- Нагрузки ----

    private async Task EditLoad(int caseId, int index)
    {
        if (!_doc.Index.LoadCases.TryGetValue(caseId, out var lc) || index >= lc.Loads.Count) return;
        var load = lc.Loads[index];
        string where = $"Загружение «{lc.Name}».";
        Load? updated = null;
        switch (load)
        {
            case NodalLoad n:
            {
                var f = new[] { Fld("Узел", n.NodeId.ToString()), Fld($"Fx, {F.Label}", N(n.Fx, F.Si)), Fld($"Fy, {F.Label}", N(n.Fy, F.Si)), Fld($"M, {Mo.Label} (против часовой +)", N(n.Mz, Mo.Si)) };
                var r = await Dialogs.Form(this, "Сила в узле", where + " Глобальные оси: X вправо, Y вверх.", f);
                if (r is null || !Parse(r, f, out var v)) return;
                if (!_doc.Index.Nodes.ContainsKey((int)v[0])) { ShowMessage("Нет такого узла.", error: true); return; }
                updated = new NodalLoad((int)v[0], v[1] * F.Si, v[2] * F.Si, v[3] * Mo.Si);
                break;
            }
            case BarPointLoad p:
            {
                var f = new[] { Fld("Стержень", p.BarId.ToString()), Fld($"Расстояние от начала a, {L.Label}", N(p.Position, L.Si)),
                                Fld($"Fx, {F.Label}", N(p.Fx, F.Si)), Fld($"Fy, {F.Label}", N(p.Fy, F.Si)), Fld($"M, {Mo.Label}", N(p.Mz, Mo.Si)) };
                var r = await Dialogs.Form(this, "Сила на стержне", where, f, checks: new[] { new Dialogs.FormCheck("Компоненты в местных осях стержня", p.Axes == LoadAxes.Local) });
                if (r is null || !Parse(r, f, out var v)) return;
                if (!_doc.Index.Bars.ContainsKey((int)v[0])) { ShowMessage("Нет такого стержня.", error: true); return; }
                updated = new BarPointLoad((int)v[0], v[1] * L.Si, v[2] * F.Si, v[3] * F.Si, v[4] * Mo.Si, r.Checks[0] ? LoadAxes.Local : LoadAxes.Global);
                break;
            }
            case BarDistributedLoad d:
            {
                var f = new[] { Fld("Стержень", d.BarId.ToString()), Fld($"Начало участка, {L.Label}", N(d.Start, L.Si)),
                                Fld($"Конец участка, {L.Label} (пусто — до конца)", d.End is { } e ? N(e, L.Si) : ""),
                                Fld($"q в начале, {Q.Label}", N(d.Q1, Q.Si)), Fld($"q в конце, {Q.Label}", N(d.Q2, Q.Si)) };
                var r = await Dialogs.Form(this, "Распределённая нагрузка", where + " Равномерная — q в начале и в конце одинаковы.", f,
                    new[] { new Dialogs.FormChoice("Направление", LoadDirections, Math.Max(0, Array.IndexOf(LoadDirectionValues, d.Direction))) },
                    new[] { new Dialogs.FormCheck("На проекцию (снег, ветер на наклонный стержень)", d.Projected) });
                if (r is null || !Parse(r, f, out var v, 2)) return;
                if (!_doc.Index.Bars.ContainsKey((int)v[0])) { ShowMessage("Нет такого стержня.", error: true); return; }
                updated = new BarDistributedLoad((int)v[0], v[3] * Q.Si, v[4] * Q.Si, LoadDirectionValues[Math.Max(0, r.Choices[0])],
                    v[1] * L.Si, double.IsNaN(v[2]) ? null : v[2] * L.Si, r.Checks[0]);
                break;
            }
            case BarTemperatureLoad t:
            {
                var f = new[] { Fld("Стержень", t.BarId.ToString()), Fld("Нагрев оси ΔT, °C", N(t.DeltaT)), Fld("Перепад ΔTy = T(+y) − T(−y), °C", N(t.Gradient)) };
                var r = await Dialogs.Form(this, "Температура", where + " α — у материала, высота h = 2I/W — у сечения.", f);
                if (r is null || !Parse(r, f, out var v)) return;
                if (!_doc.Index.Bars.ContainsKey((int)v[0])) { ShowMessage("Нет такого стержня.", error: true); return; }
                updated = new BarTemperatureLoad((int)v[0], v[1], v[2]);
                break;
            }
            case SupportDisplacement sd:
            {
                var f = new[] { Fld("Узел с опорой", sd.NodeId.ToString()), Fld("Δx, мм", N(sd.Dx, mm)), Fld("Δy, мм (осадка вниз — минус)", N(sd.Dy, mm)), Fld("φ, мрад", N(sd.Rz, 1e-3)) };
                var r = await Dialogs.Form(this, "Смещение опоры", where + " Только по закреплённым направлениям опоры.", f);
                if (r is null || !Parse(r, f, out var v)) return;
                if (!_doc.Index.SupportsByNode.ContainsKey((int)v[0])) { ShowMessage("В этом узле нет опоры.", error: true); return; }
                updated = new SupportDisplacement((int)v[0], v[1] * mm, v[2] * mm, v[3] * 1e-3);
                break;
            }
        }
        if (updated is null) return;
        _doc.Edit(m => m.LoadCases.First(c => c.Id == caseId).Loads[index] = updated);
        _doc.Select(new Selection.LoadSel(caseId, index));
    }

    // ---- Удаление из дерева ----

    internal void DeleteObject(string key)
    {
        static int Id(string k, string prefix) => int.TryParse(k[prefix.Length..], out int id) ? id : -1;
        if (key.StartsWith(ObjectKey.Node)) _doc.Edit(m => m.DeleteNode(Id(key, ObjectKey.Node)));
        else if (key.StartsWith(ObjectKey.Bar)) _doc.Edit(m => m.DeleteBar(Id(key, ObjectKey.Bar)));
        else if (key.StartsWith(ObjectKey.Support)) _doc.Edit(m => m.RemoveSupport(Id(key, ObjectKey.Support)));
        else if (key.StartsWith(ObjectKey.Section)) DeleteUsed(new[] { Id(key, ObjectKey.Section) }, isSection: true);
        else if (key.StartsWith(ObjectKey.Material)) DeleteUsed(new[] { Id(key, ObjectKey.Material) }, isSection: false);
        else if (key.StartsWith(PanelKey.CasePrefix))
        {
            if (_doc.Model.LoadCases.Count <= 1) { ShowMessage("Должно остаться хотя бы одно загружение.", error: true); return; }
            _doc.Edit(m => m.DeleteLoadCase(Id(key, PanelKey.CasePrefix)));
        }
        else if (key.StartsWith(PanelKey.ComboPrefix)) { int id = Id(key, PanelKey.ComboPrefix); _doc.Edit(m => m.Combinations.RemoveAll(c => c.Id == id)); }
        else if (key.StartsWith(ObjectKey.Load))
        {
            var parts = key[ObjectKey.Load.Length..].Split('/');
            if (parts.Length == 2 && int.TryParse(parts[0], out int c) && int.TryParse(parts[1], out int i))
                _doc.Edit(m => { var lc = m.LoadCases.First(x => x.Id == c); if (i < lc.Loads.Count) lc.Loads.RemoveAt(i); });
        }
    }
}
