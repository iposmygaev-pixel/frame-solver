using Sopromat.Core.Model;

namespace Sopromat.Core.Analysis;

/// <summary>Проверка расчётной схемы до расчёта. Собирает все ошибки сразу.</summary>
public static class ModelValidator
{
    public static IReadOnlyList<string> Check(StructuralModel m)
    {
        var errors = new List<string>();
        // Длины в сообщениях — в единицах проекта, как их вводит пользователь.
        bool mm = m.Units == UnitPreset.Mechanical;
        string unit = mm ? "мм" : "м";
        string Len(double v) => (mm ? v * 1e3 : v).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        void Duplicates<T>(IEnumerable<T> items, Func<T, int> id, string what)
        {
            foreach (var g in items.GroupBy(id).Where(g => g.Count() > 1))
                errors.Add($"{what}: повторяется номер {g.Key}.");
        }

        Duplicates(m.Nodes, n => n.Id, "Узлы");
        Duplicates(m.Bars, b => b.Id, "Стержни");
        Duplicates(m.Materials, x => x.Id, "Материалы");
        Duplicates(m.Sections, x => x.Id, "Сечения");
        Duplicates(m.LoadCases, x => x.Id, "Загружения");
        Duplicates(m.Combinations, x => x.Id, "Сочетания");
        foreach (var g in m.Supports.GroupBy(s => s.NodeId).Where(g => g.Count() > 1))
            errors.Add($"В узле {g.Key} задано несколько опор.");

        var nodes = m.Nodes.GroupBy(n => n.Id).ToDictionary(g => g.Key, g => g.First());
        var bars = m.Bars.GroupBy(b => b.Id).ToDictionary(g => g.Key, g => g.First());
        var materials = m.Materials.Select(x => x.Id).ToHashSet();
        var sections = m.Sections.Select(x => x.Id).ToHashSet();

        if (m.Bars.Count == 0) errors.Add("В схеме нет ни одного стержня.");
        foreach (var n in m.Nodes.Where(n => !double.IsFinite(n.X) || !double.IsFinite(n.Y)))
            errors.Add($"Узел {n.Id}: неверные координаты.");

        foreach (var x in m.Materials.Where(x => !(x.E > 0)))
            errors.Add($"Материал {x.Id}: модуль упругости должен быть положительным.");
        foreach (var x in m.Sections.Where(x => !(x.A > 0) || !(x.I > 0)))
            errors.Add($"Сечение {x.Id}: площадь и момент инерции должны быть положительными.");
        foreach (var x in m.Sections.Where(x => x.W < 0))
            errors.Add($"Сечение {x.Id}: момент сопротивления не может быть отрицательным.");
        foreach (var x in m.Materials.Where(x => x.YieldStrength < 0 || x.UltimateStrength < 0))
            errors.Add($"Материал {x.Id}: прочностные характеристики не могут быть отрицательными.");
        if (m.LoadCases.Any(c => c.SelfWeight))
            foreach (var x in m.Materials.Where(x => !(x.Density > 0) && m.Bars.Any(b => b.MaterialId == x.Id)))
                errors.Add($"Материал {x.Id} «{x.Name}»: для собственного веса задайте плотность.");
        foreach (var x in m.Materials.Where(x => x.Density < 0))
            errors.Add($"Материал {x.Id}: плотность не может быть отрицательной.");
        foreach (var b in m.Bars.Where(b => !(b.BucklingFactor > 0)))
            errors.Add($"Стержень {b.Id}: коэффициент приведения длины μ должен быть положительным.");
        foreach (var x in m.Sections.Where(x => x.IMin < 0))
            errors.Add($"Сечение {x.Id}: Imin не может быть отрицательным.");
        if (!(m.Design.StabilitySafetyFactor > 0))
            errors.Add("Коэффициент запаса устойчивости должен быть положительным.");
        if (!(m.Design.SafetyFactor > 0))
            errors.Add("Коэффициент запаса должен быть положительным.");

        var barLength = new Dictionary<int, double>();
        foreach (var b in m.Bars)
        {
            bool ok = true;
            if (!nodes.ContainsKey(b.StartNodeId)) { errors.Add($"Стержень {b.Id}: нет узла {b.StartNodeId}."); ok = false; }
            if (!nodes.ContainsKey(b.EndNodeId)) { errors.Add($"Стержень {b.Id}: нет узла {b.EndNodeId}."); ok = false; }
            if (!materials.Contains(b.MaterialId)) errors.Add($"Стержень {b.Id}: нет материала {b.MaterialId}.");
            if (!sections.Contains(b.SectionId)) errors.Add($"Стержень {b.Id}: нет сечения {b.SectionId}.");
            if (!ok) continue;
            var n1 = nodes[b.StartNodeId]; var n2 = nodes[b.EndNodeId];
            double len = Math.Sqrt(Math.Pow(n2.X - n1.X, 2) + Math.Pow(n2.Y - n1.Y, 2));
            if (len < 1e-9) errors.Add($"Стержень {b.Id}: нулевая длина.");
            else barLength[b.Id] = len;
        }

        var connected = m.Bars.SelectMany(b => new[] { b.StartNodeId, b.EndNodeId }).ToHashSet();
        foreach (var n in m.Nodes.Where(n => !connected.Contains(n.Id)))
            errors.Add($"Узел {n.Id} не соединён ни с одним стержнем.");

        foreach (var s in m.Supports)
        {
            if (!nodes.ContainsKey(s.NodeId)) errors.Add($"Опора ссылается на несуществующий узел {s.NodeId}.");
            if (s.SpringX < 0 || s.SpringY < 0 || s.SpringRz < 0)
                errors.Add($"Опора в узле {s.NodeId}: жёсткость пружины не может быть отрицательной.");
            if (!Finite(s.Angle, s.SpringX, s.SpringY, s.SpringRz))
                errors.Add($"Опора в узле {s.NodeId}: неверный угол или жёсткость пружины.");
        }

        if (m.LoadCases.Count == 0) errors.Add("Нет ни одного загружения.");

        foreach (var lc in m.LoadCases)
        {
            string where = $"Загружение «{lc.Name}»";
            foreach (var load in lc.Loads)
            {
                // NaN или бесконечность (например, после ошибочного ввода) молча испортили бы весь расчёт.
                if (!Finite(Values(load)))
                {
                    errors.Add($"{where}: неверное значение нагрузки ({Describe(load)}) — нечисловое или бесконечное.");
                    continue;
                }
                switch (load)
                {
                    case NodalLoad n when !nodes.ContainsKey(n.NodeId):
                        errors.Add($"{where}: нагрузка на несуществующий узел {n.NodeId}.");
                        break;
                    case SupportDisplacement sd:
                        if (!m.Supports.Any(s => s.NodeId == sd.NodeId))
                            errors.Add($"{where}: смещение задано в узле {sd.NodeId} без опоры.");
                        if (!double.IsFinite(sd.Dx) || !double.IsFinite(sd.Dy) || !double.IsFinite(sd.Rz))
                            errors.Add($"{where}: неверное смещение опоры в узле {sd.NodeId}.");
                        break;
                    case BarTemperatureLoad t:
                        if (!bars.TryGetValue(t.BarId, out var tb)) { errors.Add($"{where}: температура на несуществующем стержне {t.BarId}."); break; }
                        var tm = m.Materials.FirstOrDefault(x => x.Id == tb.MaterialId);
                        var ts = m.Sections.FirstOrDefault(x => x.Id == tb.SectionId);
                        if (tm is not null && !(tm.ThermalExpansion > 0))
                            errors.Add($"{where}: у материала «{tm.Name}» не задан коэффициент температурного расширения α.");
                        if (t.Gradient != 0 && ts is not null && !(ts.Height > 0))
                            errors.Add($"{where}: для перепада температур по высоте у сечения «{ts.Name}» нужен W (высота h = 2I/W).");
                        break;
                    case BarPointLoad p:
                        if (!barLength.TryGetValue(p.BarId, out double lp))
                            errors.Add($"{where}: нагрузка на несуществующий стержень {p.BarId}.");
                        else if (!(p.Position >= -1e-9 * lp && p.Position <= lp * (1 + 1e-9)))
                            errors.Add($"{where}: точка приложения силы {Len(p.Position)} {unit} вне стержня {p.BarId} (L = {Len(lp)} {unit}).");
                        break;
                    case BarDistributedLoad d:
                        if (!barLength.TryGetValue(d.BarId, out double ld))
                            errors.Add($"{where}: нагрузка на несуществующий стержень {d.BarId}.");
                        else
                        {
                            double end = d.End ?? ld;
                            if (!(d.Start >= -1e-9 * ld && end <= ld * (1 + 1e-9) && end > d.Start))
                                errors.Add($"{where}: неверный участок распределённой нагрузки [{Len(d.Start)}; {Len(end)}] {unit} на стержне {d.BarId} (L = {Len(ld)} {unit}).");
                        }
                        break;
                }
            }
        }

        var caseIds = m.LoadCases.Select(c => c.Id).ToHashSet();
        foreach (var c in m.Combinations)
        {
            if (c.Terms.Count == 0) errors.Add($"Сочетание «{c.Name}» пустое.");
            foreach (var t in c.Terms.Where(t => !caseIds.Contains(t.LoadCaseId)))
                errors.Add($"Сочетание «{c.Name}» ссылается на несуществующее загружение {t.LoadCaseId}.");
            foreach (var t in c.Terms.Where(t => !double.IsFinite(t.Factor)))
                errors.Add($"Сочетание «{c.Name}»: неверный коэффициент при загружении {t.LoadCaseId}.");
        }

        return errors;
    }

    private static bool Finite(params double[] values) => values.All(double.IsFinite);

    /// <summary>Числовые значения нагрузки, кроме координат участка (их проверяют отдельно).</summary>
    private static double[] Values(Load load) => load switch
    {
        NodalLoad n => new[] { n.Fx, n.Fy, n.Mz },
        BarPointLoad p => new[] { p.Fx, p.Fy, p.Mz },
        BarDistributedLoad d => new[] { d.Q1, d.Q2 },
        BarTemperatureLoad t => new[] { t.DeltaT, t.Gradient },
        SupportDisplacement sd => new[] { sd.Dx, sd.Dy, sd.Rz },
        _ => Array.Empty<double>(),
    };

    private static string Describe(Load load) => load switch
    {
        NodalLoad n => $"узел {n.NodeId}",
        BarPointLoad p => $"сила на стержне {p.BarId}",
        BarDistributedLoad d => $"распределённая на стержне {d.BarId}",
        BarTemperatureLoad t => $"температура стержня {t.BarId}",
        SupportDisplacement sd => $"смещение опоры {sd.NodeId}",
        _ => "?",
    };

    public static void Validate(StructuralModel model)
    {
        var errors = Check(model);
        if (errors.Count > 0) throw new ModelValidationException(errors);
    }
}
