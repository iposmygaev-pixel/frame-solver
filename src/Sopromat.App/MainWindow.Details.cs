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

/// <summary>
/// Панель «Подробности» (Details view Ansys): свойства выбранного пункта дерева или выделенного на схеме объекта,
/// по категориям «Область», «Определение», «Результаты». Значения правятся прямо в ячейках (Enter — применить, Esc — вернуть).
/// </summary>
public partial class MainWindow
{
    private void RefreshProperties()
    {
        // Не перестраиваем панель, пока в ней идёт ввод — иначе пропадёт набираемое значение.
        if ((FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<ScrollViewer>() == PropertiesPanel) return;
        var d = new DetailsGrid();
        string title = BuildDetails(d);
        DetailsCaption.Text = $"Подробности «{title}»";
        PropertiesPanel.Content = d.Root;
    }

    /// <summary>Заполнить панель; возвращает имя объекта для заголовка.</summary>
    private string BuildDetails(DetailsGrid d)
    {
        // Сечение или материал в дереве подсвечивают свои стержни — подробности всё равно о самом пункте.
        if (SelectedTreeKey is { } k && (k.StartsWith(ObjectKey.Section) || k.StartsWith(ObjectKey.Material))) return ItemDetails(d, k);
        if (_doc.SelectionCount > 1) return GroupDetails(d);
        switch (_doc.Selected)
        {
            case Selection.LoadSel ls when _doc.Index.LoadCases.TryGetValue(ls.CaseId, out var lc) && ls.Index < lc.Loads.Count:
                return LoadDetails(d, lc, ls.Index);
            case Selection.NodeSel ns when _doc.Index.Nodes.TryGetValue(ns.Id, out var node):
                return _doc.Index.SupportsByNode.TryGetValue(ns.Id, out var sup) && SelectedTreeKey == ObjectKey.Support + ns.Id
                    ? SupportDetails(d, sup) : NodeDetails(d, node);
            case Selection.BarSel bs when _doc.Index.Bars.TryGetValue(bs.Id, out var bar):
                return BarDetails(d, bar);
        }
        return SelectedTreeKey is { } key ? ItemDetails(d, key) : ItemDetails(d, KeyModel);
    }

    // ---------- Общие помощники ----------

    /// <summary>Числовое поле в единицах проекта; неверное значение — сообщение, модель не меняется.</summary>
    private void Num(DetailsGrid d, string label, double si, Unit unit, Func<double, string?> check, Action<StructuralModel, double> apply, bool missing = false) =>
        Num(d, $"{label}, {unit.Label}", si, unit.Si, check, apply, missing);

    private void Num(DetailsGrid d, string label, double si, double scale, Func<double, string?> check, Action<StructuralModel, double> apply, bool missing = false)
        => d.Number(label, si, scale, check, x => _doc.Edit(m => apply(m, x)), text => { ShowMessage(text, error: true); RefreshProperties(); }, missing, format: "0.######");

    private static string? Any(double _) => null;
    private static string? Positive(double v) => v > 0 ? null : "Значение должно быть положительным.";
    private static string? NonNegative(double v) => v >= 0 ? null : "Значение не может быть отрицательным.";

    private void NameField(DetailsGrid d, string value, Action<StructuralModel, string> apply) =>
        d.Field("Название", value, t => { if (!string.IsNullOrWhiteSpace(t)) _doc.Edit(m => apply(m, t.Trim())); else RefreshProperties(); });

    // ---------- Пункты дерева ----------

    private string ItemDetails(DetailsGrid d, string key)
    {
        var m = _doc.Model;
        var st = EvaluateSteps();
        static int Id(string k, string prefix) => int.TryParse(k[prefix.Length..], out int id) ? id : -1;

        if (key.StartsWith(ObjectKey.Section) && _doc.Index.Sections.TryGetValue(Id(key, ObjectKey.Section), out var sec)) return SectionDetails(d, sec);
        if (key.StartsWith(ObjectKey.Material) && _doc.Index.Materials.TryGetValue(Id(key, ObjectKey.Material), out var mat)) return MaterialDetails(d, mat);
        if (key.StartsWith(PanelKey.CasePrefix) && _doc.Index.LoadCases.TryGetValue(Id(key, PanelKey.CasePrefix), out var lc)) return CaseDetails(d, lc);
        if (key.StartsWith(PanelKey.ComboPrefix) && _doc.Index.Combinations.TryGetValue(Id(key, PanelKey.ComboPrefix), out var combo)) return ComboDetails(d, combo);
        if (key.StartsWith(ResultPrefix) || key is PanelKey.Reactions or PanelKey.Displacements) return ResultDetails(d, key);

        switch (key)
        {
            case KeyProject or KeyModel:
                d.Category("Сведения");
                d.Info("Файл", _doc.FilePath ?? "не сохранён");
                d.Choice("Единицы", new[] { "мм, Н, Н·м (машиностроение)", "м, кН, кН·м (строительство)" },
                    m.Units == UnitPreset.Mechanical ? 0 : 1, i => _doc.Edit(x => x.Units = i == 0 ? UnitPreset.Mechanical : UnitPreset.Structural));
                d.Category("Статистика");
                d.Info("Узлы", m.Nodes.Count.ToString());
                d.Info("Стержни", m.Bars.Count.ToString());
                d.Info("Опоры", m.Supports.Count.ToString());
                d.Info("Загружения", m.LoadCases.Count.ToString());
                d.Info("Сочетания", m.Combinations.Count.ToString());
                return key == KeyProject ? "Проект" : "Модель";

            case PanelKey.StepPrefix + nameof(WorkStep.Geometry):
            {
                d.Category("Статистика");
                d.Info("Узлы", m.Nodes.Count.ToString());
                d.Info("Стержни", m.Bars.Count.ToString());
                d.Info($"Суммарная длина, {L.Label}", Short(L.From(m.Bars.Sum(b => _doc.Index.Length(b)))));
                double mass = m.Bars.Sum(b => (_doc.Index.Materials.GetValueOrDefault(b.MaterialId)?.Density ?? 0) *
                                              (_doc.Index.Sections.GetValueOrDefault(b.SectionId)?.A ?? 0) * _doc.Index.Length(b));
                if (mass > 0) d.Info("Масса, кг", Short(mass));
                d.Info("Состояние", st[WorkStep.Geometry].Text, st[WorkStep.Geometry].Mark == Mark.Error);
                d.Actions(("Стержень (B)", () => SetTool(Tool.Bar)), ("Узел", () => SetTool(Tool.Node)), ("Шарнир", () => SetTool(Tool.Hinge)),
                    ("Таблица узлов", () => ShowPanel(PanelKey.Nodes)));
                return "Геометрия";
            }

            case KeyMaterials:
                d.Category("Материалы");
                foreach (var x in m.Materials)
                    d.Info(x.Name, $"E {Short(x.E / 1e9)} ГПа, σт {(x.YieldStrength > 0 ? Short(x.YieldStrength / 1e6) + " МПа" : "—")}");
                d.Actions(("Из справочника…", AddCatalogMaterial), ("Новый (сталь)", () => _doc.Edit(x => x.AddMaterial(Material.Steel()))));
                return "Материалы";

            case PanelKey.StepPrefix + nameof(WorkStep.Sections):
                d.Category("Сечения");
                foreach (var s in m.Sections)
                    d.Info(s.Name, $"A {Short(Ar.From(s.A))} {Ar.Label}, I {Short(In.From(s.I))} {In.Label}");
                d.Note("Назначить стержням: выделите их на схеме и выберите сечение в «Подробностях».");
                return "Поперечные сечения";

            case KeyAnalysis:
                d.Category("Определение");
                d.Info("Тип анализа", "Статический, линейный");
                d.Info("Метод", "МКЭ, стержни Эйлера–Бернулли");
                d.Category("Состояние");
                d.Info("Опоры", st[WorkStep.Supports].Text, st[WorkStep.Supports].Mark == Mark.Error);
                d.Info("Нагрузки", st[WorkStep.Loads].Text);
                d.Info("Расчёт", st[WorkStep.Results].Text, st[WorkStep.Results].Mark == Mark.Error);
                d.Note("Правая кнопка → «Вставить»: опоры, нагрузки, загружения и сочетания.");
                return "Статический прочностной расчёт";

            case KeySettings:
                d.Category("Проверка прочности");
                Num(d, "Коэффициент запаса n", m.Design.SafetyFactor, 1, Positive, (x, v) => x.Design.SafetyFactor = v);
                d.Info("Допускаемое напряжение", "[σ] = σт / n");
                d.Category("Устойчивость");
                Num(d, "Требуемый запас nу", m.Design.StabilitySafetyFactor, 1, Positive, (x, v) => x.Design.StabilitySafetyFactor = v);
                d.Category("Решатель");
                d.Info("Разложение", "Холецкого, ленточное, с уточнением");
                d.Info("Расчёт", "автоматически после каждого изменения");
                return "Настройки анализа";

            case PanelKey.StepPrefix + nameof(WorkStep.Results) or KeySolutionInfo:
            {
                d.Category("Состояние");
                d.Info("Расчёт", st[WorkStep.Results].Text, st[WorkStep.Results].Mark == Mark.Error);
                if (_doc.ActiveResult is { } r)
                {
                    d.Info("Показано", r.Name);
                    var sm = _doc.SummaryFor(r);
                    if (sm.Count > 0)
                    {
                        d.Category("Максимумы");
                        d.Info($"|M|max, {Mo.Label}", Short(Mo.From(sm.Max(x => Math.Max(Math.Abs(x.M.Max), Math.Abs(x.M.Min))))));
                        d.Info($"|N|max, {F.Label}", Short(F.From(sm.Max(x => Math.Max(Math.Abs(x.Start.N), Math.Abs(x.End.N))))));
                        d.Info("|w|max, мм", Short(r.Displacements.Values.Max(x => Math.Sqrt(x.Ux * x.Ux + x.Uy * x.Uy)) / mm));
                    }
                }
                foreach (var w in _doc.Result?.Warnings ?? Array.Empty<string>()) d.Note(w, error: true);
                return key == KeySolutionInfo ? "Информация о решении" : "Решение";
            }

            case PanelKey.Strength:
            {
                d.Category("Определение");
                Num(d, "Коэффициент запаса n", m.Design.SafetyFactor, 1, Positive, (x, v) => x.Design.SafetyFactor = v);
                d.Info("Критерий", "σ = |N|/A + |M|/W ≤ σт / n, по огибающей");
                d.Category("Результаты");
                if (_doc.Strength.Where(s => s.Status != StrengthStatus.NoData).MaxBy(s => s.Utilization) is { } worst)
                    d.Info("Макс. K = σ/[σ]", $"{worst.Utilization:F2} (стержень {worst.BarId})", worst.Utilization > 1);
                int bad = _doc.Strength.Count(s => s.Status == StrengthStatus.Exceeded);
                d.Info("Не проходят", bad == 0 ? "нет" : $"{bad} стерж.", bad > 0);
                d.Actions(("Подобрать профиль…", SelectProfileForSection));
                return "Прочность";
            }

            case PanelKey.Stability:
                d.Category("Определение");
                Num(d, "Требуемый запас nу", m.Design.StabilitySafetyFactor, 1, Positive, (x, v) => x.Design.StabilitySafetyFactor = v);
                d.Category("Результаты");
                if (_doc.Stability.Where(s => s.CriticalFactor is not null).Select(s => s.CriticalFactor!.Value).DefaultIfEmpty(double.NaN).Min() is var min && !double.IsNaN(min))
                    d.Info("Мин. коэффициент λкр", $"{min:F2}", min < m.Design.StabilitySafetyFactor);
                else d.Info("Рама в целом", _doc.IsStabilityCalculating ? "идёт расчёт…" : "нет сжатых стержней");
                int insufficient = _doc.Buckling.Count(b => b.Status == BucklingStatus.Insufficient);
                d.Info("Стержней с недостаточным nу", insufficient.ToString(), insufficient > 0);
                return "Устойчивость";
        }
        d.Note("Выберите пункт дерева или объект на схеме.");
        return "—";
    }

    private string ResultDetails(DetailsGrid d, string key)
    {
        d.Category("Определение");
        d.Info("Тип", key switch
        {
            "res:N" => "Продольная сила N", "res:Q" => "Поперечная сила Q", "res:M" => "Изгибающий момент M (на растянутом волокне)",
            "res:Deformed" => "Деформированная схема", PanelKey.Reactions => "Реакции опор", _ => "Перемещения узлов",
        });
        var items = CaseBox.ItemsSource?.Cast<CaseItem>().ToList() ?? new();
        d.Choice("Загружение / сочетание", items.Select(i => i.Text).ToList(), items.FindIndex(i => i.Key == _doc.ActiveKey),
            i => _doc.SetActive(items[i].Key));
        if (_doc.ActiveResult is not { } r) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: _doc.Error is not null); return "Результат"; }
        d.Category("Результаты");
        var sm = _doc.SummaryFor(r);
        switch (key)
        {
            case "res:N" when sm.Count > 0:
                d.Info($"Максимум, {F.Label}", Short(F.From(sm.Max(x => Math.Max(x.Start.N, x.End.N)))));
                d.Info($"Минимум, {F.Label}", Short(F.From(sm.Min(x => Math.Min(x.Start.N, x.End.N)))));
                break;
            case "res:Q" when sm.Count > 0:
                d.Info($"Максимум, {F.Label}", Short(F.From(sm.Max(x => Math.Max(x.Start.Q, x.End.Q)))));
                d.Info($"Минимум, {F.Label}", Short(F.From(sm.Min(x => Math.Min(x.Start.Q, x.End.Q)))));
                break;
            case "res:M" when sm.Count > 0:
                d.Info($"Максимум, {Mo.Label}", Short(Mo.From(sm.Max(x => x.M.Max))));
                d.Info($"Минимум, {Mo.Label}", Short(Mo.From(sm.Min(x => x.M.Min))));
                break;
            case "res:Deformed" or PanelKey.Displacements:
                var worst = r.Displacements.Values.MaxBy(x => x.Ux * x.Ux + x.Uy * x.Uy);
                d.Info("Макс. перемещение, мм", Short(Math.Sqrt(worst.Ux * worst.Ux + worst.Uy * worst.Uy) / mm));
                d.Info("Узел", worst.NodeId.ToString());
                break;
            case PanelKey.Reactions:
                d.Info($"ΣRx, {F.Label}", Short(F.From(r.Reactions.Sum(x => x.Rx))));
                d.Info($"ΣRy, {F.Label}", Short(F.From(r.Reactions.Sum(x => x.Ry))));
                break;
        }
        return key switch
        {
            "res:N" => "Эпюра N", "res:Q" => "Эпюра Q", "res:M" => "Эпюра M", "res:Deformed" => "Деформированная схема",
            PanelKey.Reactions => "Реакции опор", _ => "Перемещения узлов",
        };
    }

    // ---------- Объекты ----------

    private void SupportTool(SupportKind kind)
    {
        _settings.SupportKind = kind;
        SetTool(Tool.Support);
    }

    /// <summary>Переименовать (F2): сечение, материал, загружение, сочетание.</summary>
    internal async Task RenameObject(string key)
    {
        static int Id(string k, string prefix) => int.TryParse(k[prefix.Length..], out int id) ? id : -1;
        var m = _doc.Model;
        string? old = key switch
        {
            _ when key.StartsWith(ObjectKey.Section) => m.Sections.FirstOrDefault(x => x.Id == Id(key, ObjectKey.Section))?.Name,
            _ when key.StartsWith(ObjectKey.Material) => m.Materials.FirstOrDefault(x => x.Id == Id(key, ObjectKey.Material))?.Name,
            _ when key.StartsWith(PanelKey.CasePrefix) => m.LoadCases.FirstOrDefault(x => x.Id == Id(key, PanelKey.CasePrefix))?.Name,
            _ when key.StartsWith(PanelKey.ComboPrefix) => m.Combinations.FirstOrDefault(x => x.Id == Id(key, PanelKey.ComboPrefix))?.Name,
            _ => null,
        };
        if (old is null) return;
        var r = await Dialogs.Form(this, "Переименовать", null, new[] { new Dialogs.FormField("Название", old) });
        if (r is null || string.IsNullOrWhiteSpace(r.Values[0])) return;
        string name = r.Values[0].Trim();
        _doc.Edit(x =>
        {
            if (key.StartsWith(ObjectKey.Section)) x.Sections.First(q => q.Id == Id(key, ObjectKey.Section)).Name = name;
            else if (key.StartsWith(ObjectKey.Material)) x.Materials.First(q => q.Id == Id(key, ObjectKey.Material)).Name = name;
            else if (key.StartsWith(PanelKey.CasePrefix)) x.LoadCases.First(q => q.Id == Id(key, PanelKey.CasePrefix)).Name = name;
            else x.Combinations.First(q => q.Id == Id(key, PanelKey.ComboPrefix)).Name = name;
        });
    }
}
