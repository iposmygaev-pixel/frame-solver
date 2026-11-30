using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Sopromat.App.Editor;
using Sopromat.App.Outline;
using Sopromat.App.Tables;
using Sopromat.Core.Design;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>«Подробности» объектов схемы: узел, опора, стержень (и группа), сечение, материал, загружение, сочетание, нагрузка.</summary>
public partial class MainWindow
{
    private string NodeDetails(DetailsGrid d, Node node)
    {
        int id = node.Id;
        d.Category("Определение");
        Num(d, "X", node.X, L, Any, (m, v) => m.Nodes.First(n => n.Id == id).X = v);
        Num(d, "Y", node.Y, L, Any, (m, v) => m.Nodes.First(n => n.Id == id).Y = v);
        var support = _doc.Index.SupportsByNode.GetValueOrDefault(id);
        var kinds = new[] { "Нет" }.Concat(SupportNames.Kinds).ToList();
        int current = support is null ? 0 : Array.IndexOf(SupportNames.Kinds, SupportNames.KindName(support)) + 1;
        if (current < 0) { kinds.Add("Особая"); current = kinds.Count - 1; }
        d.Choice("Опора", kinds, current, i =>
        {
            if (i > SupportNames.Kinds.Length) return;
            _doc.Edit(m =>
            {
                double angle = m.Supports.FirstOrDefault(s => s.NodeId == id)?.Angle ?? 0;
                if (i == 0) m.RemoveSupport(id);
                else m.SetSupport(ToolSettings.MakeSupport((SupportKind)(i - 1), id, angle));
            });
        });
        if (_doc.ActiveResult?.Displacements.GetValueOrDefault(id) is { } u)
        {
            d.Category("Результаты");
            d.Info("ux, мм", Short(u.Ux / mm)); d.Info("uy, мм", Short(u.Uy / mm)); d.Info("φ, мрад", Short(u.Rz * 1e3));
        }
        GroupActions(d);
        return $"Узел {id}";
    }

    private string SupportDetails(DetailsGrid d, Support s)
    {
        int id = s.NodeId;
        Support Sup(StructuralModel m) => m.Supports.First(x => x.NodeId == id);
        d.Category("Область");
        d.Info("Узел", id.ToString());
        d.Category("Определение");
        var kinds = SupportNames.Kinds.Append("Особая").ToList();
        int k = Array.IndexOf(SupportNames.Kinds, SupportNames.KindName(s));
        d.Choice("Тип", kinds, k < 0 ? kinds.Count - 1 : k, i =>
        {
            if (i >= SupportNames.Kinds.Length) return;
            _doc.Edit(m => { var x = Sup(m); var t = ToolSettings.MakeSupport((SupportKind)i, id, x.Angle); x.FixX = t.FixX; x.FixY = t.FixY; x.FixRz = t.FixRz; });
        });
        d.YesNo("Связь по x опоры", s.FixX, v => _doc.Edit(m => Sup(m).FixX = v));
        d.YesNo("Связь по y опоры", s.FixY, v => _doc.Edit(m => Sup(m).FixY = v));
        d.YesNo("Запрет поворота", s.FixRz, v => _doc.Edit(m => Sup(m).FixRz = v));
        Num(d, "Угол осей, °", s.Angle, 1, Any, (m, v) => Sup(m).Angle = v);
        d.Category("Пружины (0 — нет)");
        Num(d, "kx", s.SpringX, Ks, NonNegative, (m, v) => Sup(m).SpringX = v);
        Num(d, "ky", s.SpringY, Ks, NonNegative, (m, v) => Sup(m).SpringY = v);
        Num(d, "kφ", s.SpringRz, Kr, NonNegative, (m, v) => Sup(m).SpringRz = v);
        if (_doc.ActiveResult?.Reactions.FirstOrDefault(r => r.NodeId == id) is { } re && _doc.ActiveResult.Reactions.Any(r => r.NodeId == id))
        {
            d.Category($"Реакции — «{_doc.ActiveResult.Name}»");
            d.Info($"Rx, {F.Label}", Short(F.From(re.Rx))); d.Info($"Ry, {F.Label}", Short(F.From(re.Ry))); d.Info($"M, {Mo.Label}", Short(Mo.From(re.Mz)));
        }
        d.Actions(("Удалить опору", () => DeleteObject(ObjectKey.Support + id)));
        return $"{SupportNames.KindName(s)} — узел {id}";
    }

    private string BarDetails(DetailsGrid d, Bar bar)
    {
        var m0 = _doc.Model;
        d.Category("Область");
        d.Info("Узлы", $"{bar.StartNodeId} → {bar.EndNodeId}");
        d.Info($"Длина, {L.Label}", Short(L.From(_doc.Index.Length(bar))));
        d.Category("Определение");
        BarFields(d, bar.SectionId, bar.MaterialId, bar.BucklingFactor);
        d.YesNo("Шарнир в начале", bar.StartHinge, v => ForSelectedBars(b => b.StartHinge = v));
        d.YesNo("Шарнир в конце", bar.EndHinge, v => ForSelectedBars(b => b.EndHinge = v));
        if (_doc.ActiveResult is { } r && r.Bars.ContainsKey(bar.Id) && _doc.SummaryFor(r).FirstOrDefault(x => x.BarId == bar.Id) is { } sm)
        {
            d.Category($"Результаты — «{r.Name}»");
            d.Info($"N, {F.Label}", $"{Short(F.From(sm.Start.N))} … {Short(F.From(sm.End.N))}");
            d.Info($"M max / min, {Mo.Label}", $"{Short(Mo.From(sm.M.Max))} / {Short(Mo.From(sm.M.Min))}");
        }
        if (_doc.Strength.FirstOrDefault(x => x.BarId == bar.Id) is { Status: not StrengthStatus.NoData } st)
        {
            d.Category("Проверка");
            d.Info("σ, МПа", Short(st.SigmaMax / MPa));
            d.Info("K = σ/[σ]", $"{st.Utilization:F2}", st.Utilization > 1);
            if (_doc.BucklingOf(bar.Id) is { Status: not BucklingStatus.NotCompressed } bk)
                d.Info("Устойчивость λ / nу", $"{bk.Slenderness:F0} / {bk.Safety:F2}", bk.Status == BucklingStatus.Insufficient);
        }
        GroupActions(d);
        return $"Стержень {bar.Id}";
    }

    private string GroupDetails(DetailsGrid d)
    {
        d.Category("Выделено");
        d.Info("Узлов", _doc.SelectedNodes.Count.ToString());
        d.Info("Стержней", _doc.SelectedBars.Count.ToString());
        if (_doc.SelectedBars.Count > 0)
        {
            d.Category("Назначить стержням");
            BarFields(d, null, null, null);
            d.Actions(("Шарниры по концам", () => ForSelectedBars(b => { b.StartHinge = true; b.EndHinge = true; })),
                ("Жёсткие концы", () => ForSelectedBars(b => { b.StartHinge = false; b.EndHinge = false; })));
        }
        GroupActions(d);
        return "группа";
    }

    /// <summary>Сечение, материал, μ — для одного стержня или группы (null — «не менять»).</summary>
    private void BarFields(DetailsGrid d, int? sectionId, int? materialId, double? mu)
    {
        var m = _doc.Model;
        const string keep = "— не менять —";
        var sections = m.Sections.Select(s => s.Name).ToList();
        var materials = m.Materials.Select(s => s.Name).ToList();
        int offset = sectionId is null ? 1 : 0;
        if (offset == 1) { sections.Insert(0, keep); materials.Insert(0, keep); }
        int si = sectionId is { } sid ? m.Sections.FindIndex(s => s.Id == sid) : 0;
        int mi = materialId is { } mid ? m.Materials.FindIndex(s => s.Id == mid) : 0;
        d.Choice("Сечение", sections, si, i => { if (i - offset >= 0) { int id = m.Sections[i - offset].Id; ForSelectedBars(b => b.SectionId = id); } });
        d.Choice("Материал", materials, mi, i => { if (i - offset >= 0) { int id = m.Materials[i - offset].Id; ForSelectedBars(b => b.MaterialId = id); } });
        d.Field("Коэффициент μ", mu is { } x ? N(x) : "", v =>
        {
            if (TryParse(v, out var k) && k > 0) ForSelectedBars(b => b.BucklingFactor = k);
            else { ShowMessage("μ должен быть положительным числом.", error: true); RefreshProperties(); }
        });
    }

    private void GroupActions(DetailsGrid d)
    {
        var sel = _doc.SelectionCount == 1 ? _doc.Selected : null;
        d.Actions(("Параметры…", () => { if (sel is not null) _ = EditSelection(sel); }), ("Массив…", ArrayCommand), ("Зеркало…", MirrorCommand),
            ("Переместить…", MoveCommand), ("Удалить", _doc.DeleteSelected));
    }

    private string SectionDetails(DetailsGrid d, Section s)
    {
        int id = s.Id;
        Section Sec(StructuralModel m) => m.Sections.First(x => x.Id == id);
        bool used = _doc.Model.Bars.Any(b => b.SectionId == id);
        d.Category("Определение");
        NameField(d, s.Name, (m, v) => Sec(m).Name = v);
        Num(d, "Площадь A", s.A, Ar, Positive, (m, v) => Sec(m).A = v);
        Num(d, "Момент инерции I", s.I, In, Positive, (m, v) => Sec(m).I = v);
        Num(d, "Момент сопротивления W", s.W, Wm, NonNegative, (m, v) => Sec(m).W = v, missing: used && s.W <= 0);
        Num(d, "Imin (0 — равен I)", s.IMin, In, NonNegative, (m, v) => Sec(m).IMin = v);
        d.Category("Свойства");
        if (s.Height > 0) d.Info("Высота h = 2I/W, мм", Short(s.Height / mm));
        d.Info("Радиус инерции i, мм", Short(Math.Sqrt(s.EffectiveIMin / s.A) / mm));
        d.Info("Стержней", _doc.Model.Bars.Count(b => b.SectionId == id).ToString());
        if (used && s.W <= 0) d.Note("Без W прочность стержней с этим сечением не проверяется.", error: true);
        return s.Name;
    }

    private string MaterialDetails(DetailsGrid d, Material x)
    {
        int id = x.Id;
        Material Mat(StructuralModel m) => m.Materials.First(q => q.Id == id);
        bool used = _doc.Model.Bars.Any(b => b.MaterialId == id);
        d.Category("Определение");
        NameField(d, x.Name, (m, v) => Mat(m).Name = v);
        Num(d, "Модуль упругости E, МПа", x.E, MPa, Positive, (m, v) => Mat(m).E = v);
        Num(d, "Предел текучести σт, МПа", x.YieldStrength, MPa, NonNegative, (m, v) => Mat(m).YieldStrength = v, missing: used && x.YieldStrength <= 0);
        Num(d, "Временное сопр. σв, МПа", x.UltimateStrength, MPa, v => v == 0 || v >= x.YieldStrength ? null : "σв не может быть меньше σт.",
            (m, v) => Mat(m).UltimateStrength = v);
        Num(d, "Предел пропорц. σпц, МПа", x.ProportionalLimit, MPa, NonNegative, (m, v) => Mat(m).ProportionalLimit = v);
        Num(d, "Плотность ρ, кг/м³", x.Density, 1, NonNegative, (m, v) => Mat(m).Density = v,
            missing: _doc.Model.LoadCases.Any(c => c.SelfWeight) && used && x.Density <= 0);
        Num(d, "α·10⁶, 1/°C", x.ThermalExpansion, 1e-6, NonNegative, (m, v) => Mat(m).ThermalExpansion = v);
        d.Category("Использование");
        d.Info("Стержней", _doc.Model.Bars.Count(b => b.MaterialId == id).ToString());
        return x.Name;
    }

    private string CaseDetails(DetailsGrid d, LoadCase lc)
    {
        int id = lc.Id;
        d.Category("Определение");
        NameField(d, lc.Name, (m, v) => m.LoadCases.First(c => c.Id == id).Name = v);
        d.YesNo("Собственный вес (ρ·g·A)", lc.SelfWeight, v => _doc.Edit(m => m.LoadCases.First(c => c.Id == id).SelfWeight = v));
        d.YesNo("Активное", _doc.ActiveKey == id, v => { if (v) _doc.SetActive(id); });
        d.Category("Нагрузки");
        if (lc.Loads.Count == 0 && !lc.SelfWeight) d.Note("Нагрузок нет: правая кнопка → «Вставить».");
        foreach (var l in lc.Loads) d.Info(LoadName(l), LoadText(l));
        d.Actions(("Удалить загружение", () => DeleteObject(PanelKey.CasePrefix + id)));
        return $"Загружение «{lc.Name}»";
    }

    private string ComboDetails(DetailsGrid d, LoadCombination c)
    {
        int id = c.Id;
        d.Category("Определение");
        NameField(d, c.Name, (m, v) => m.Combinations.First(x => x.Id == id).Name = v);
        d.Field("Формула", CombinationFormula.Format(c), v =>
        {
            var terms = CombinationFormula.Parse(v);
            if (terms is null || terms.Any(t => !_doc.Index.LoadCases.ContainsKey(t.LoadCaseId)))
            {
                ShowMessage("Неверная формула: k*номер загружения через «+» или «−», например 1.1*1 + 1.2*2.", error: true);
                RefreshProperties();
            }
            else _doc.Edit(m => m.Combinations.First(x => x.Id == id).Terms = terms);
        });
        d.Category("Загружения");
        foreach (var lc in _doc.Model.LoadCases) d.Info(lc.Id.ToString(), lc.Name);
        d.Actions(("Удалить сочетание", () => DeleteObject(PanelKey.ComboPrefix + id)));
        return $"Сочетание «{c.Name}»";
    }

    /// <summary>Нагрузка: область (узел/стержень) и значения — правятся прямо в «Подробностях».</summary>
    private string LoadDetails(DetailsGrid d, LoadCase lc, int index)
    {
        int cid = lc.Id;
        var load = lc.Loads[index];
        T Get<T>(StructuralModel m) where T : Load => (T)m.LoadCases.First(c => c.Id == cid).Loads[index];
        double BarLength(int barId) => _doc.Index.Bars.TryGetValue(barId, out var b) ? _doc.Index.Length(b) : 0;
        void Ref(string label, int value, Func<int, bool> exists, Action<StructuralModel, int> apply) =>
            d.Field(label, value.ToString(), t =>
            {
                if (int.TryParse(t.Trim(), out int v) && exists(v)) _doc.Edit(m => apply(m, v));
                else { ShowMessage($"«{label}»: нет объекта с номером «{t}».", error: true); RefreshProperties(); }
            });

        d.Category("Область");
        d.Info("Загружение", lc.Name);
        switch (load)
        {
            case NodalLoad n:
                Ref("Узел", n.NodeId, _doc.Index.Nodes.ContainsKey, (m, v) => Get<NodalLoad>(m).NodeId = v);
                d.Category("Определение (глобальные оси)");
                Num(d, "Fx", n.Fx, F, Any, (m, v) => Get<NodalLoad>(m).Fx = v);
                Num(d, "Fy", n.Fy, F, Any, (m, v) => Get<NodalLoad>(m).Fy = v);
                Num(d, "M (против часовой +)", n.Mz, Mo, Any, (m, v) => Get<NodalLoad>(m).Mz = v);
                break;
            case BarPointLoad p:
                Ref("Стержень", p.BarId, _doc.Index.Bars.ContainsKey, (m, v) => Get<BarPointLoad>(m).BarId = v);
                Num(d, "Расстояние от начала a", p.Position, L, v => v >= 0 && v <= BarLength(p.BarId) * (1 + 1e-9) ? null : "Точка приложения — вне стержня.",
                    (m, v) => Get<BarPointLoad>(m).Position = v);
                d.Category("Определение");
                d.Choice("Оси", new[] { "Глобальные", "Местные стержня" }, p.Axes == LoadAxes.Local ? 1 : 0,
                    i => _doc.Edit(m => Get<BarPointLoad>(m).Axes = i == 1 ? LoadAxes.Local : LoadAxes.Global));
                Num(d, "Fx", p.Fx, F, Any, (m, v) => Get<BarPointLoad>(m).Fx = v);
                Num(d, "Fy", p.Fy, F, Any, (m, v) => Get<BarPointLoad>(m).Fy = v);
                Num(d, "M", p.Mz, Mo, Any, (m, v) => Get<BarPointLoad>(m).Mz = v);
                break;
            case BarDistributedLoad q:
            {
                double len = BarLength(q.BarId);
                Ref("Стержень", q.BarId, _doc.Index.Bars.ContainsKey, (m, v) => Get<BarDistributedLoad>(m).BarId = v);
                Num(d, "Начало участка", q.Start, L, v => v >= 0 && v < (q.End ?? len) ? null : "Начало участка — на стержне и до конца участка.",
                    (m, v) => Get<BarDistributedLoad>(m).Start = v);
                d.Field($"Конец участка, {L.Label}", q.End is { } e ? N(e, L.Si) : "", t =>
                {
                    if (string.IsNullOrWhiteSpace(t)) { _doc.Edit(m => Get<BarDistributedLoad>(m).End = null); return; }
                    if (TryParse(t, out double v) && v * L.Si > q.Start && v * L.Si <= len * (1 + 1e-9)) _doc.Edit(m => Get<BarDistributedLoad>(m).End = v * L.Si);
                    else { ShowMessage("Конец участка — на стержне и дальше начала (пусто — до конца стержня).", error: true); RefreshProperties(); }
                });
                d.Category("Определение");
                d.Choice("Направление", LoadDirections.Short, Math.Max(0, Array.IndexOf(LoadDirections.Values, q.Direction)),
                    i => _doc.Edit(m => Get<BarDistributedLoad>(m).Direction = LoadDirections.Values[i]));
                d.YesNo("На проекцию", q.Projected, v => _doc.Edit(m => Get<BarDistributedLoad>(m).Projected = v));
                Num(d, "q в начале", q.Q1, Q, Any, (m, v) => Get<BarDistributedLoad>(m).Q1 = v);
                Num(d, "q в конце", q.Q2, Q, Any, (m, v) => Get<BarDistributedLoad>(m).Q2 = v);
                break;
            }
            case BarTemperatureLoad t:
                Ref("Стержень", t.BarId, _doc.Index.Bars.ContainsKey, (m, v) => Get<BarTemperatureLoad>(m).BarId = v);
                d.Category("Определение");
                Num(d, "Нагрев оси ΔT, °C", t.DeltaT, 1, Any, (m, v) => Get<BarTemperatureLoad>(m).DeltaT = v);
                Num(d, "Перепад ΔTy, °C", t.Gradient, 1, Any, (m, v) => Get<BarTemperatureLoad>(m).Gradient = v);
                break;
            case SupportDisplacement s:
                Ref("Узел с опорой", s.NodeId, _doc.Index.SupportsByNode.ContainsKey, (m, v) => Get<SupportDisplacement>(m).NodeId = v);
                d.Category("Определение (оси опоры)");
                Num(d, "Δx, мм", s.Dx, mm, Any, (m, v) => Get<SupportDisplacement>(m).Dx = v);
                Num(d, "Δy, мм (осадка — минус)", s.Dy, mm, Any, (m, v) => Get<SupportDisplacement>(m).Dy = v);
                Num(d, "φ, мрад", s.Rz, 1e-3, Any, (m, v) => Get<SupportDisplacement>(m).Rz = v);
                break;
        }
        d.Actions(("Удалить", () => DeleteObject($"{ObjectKey.Load}{cid}/{index}")));
        return LoadName(load);
    }
}
