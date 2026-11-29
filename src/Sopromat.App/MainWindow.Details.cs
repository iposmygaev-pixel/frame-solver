using Avalonia.Controls;
using Avalonia.Media;
using Sopromat.App.Editor;
using Sopromat.App.Tables;
using Sopromat.Core.Design;
using Sopromat.Core.Model;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>
/// Панель «Подробности» для пунктов дерева, которые не являются объектами схемы:
/// модель, папки, загружение, сочетание — сводка, правка на месте и команды папки (как Details в Ansys).
/// </summary>
public partial class MainWindow
{
    /// <summary>Заполнить панель для пункта дерева. false — пункт не папка (показываются свойства выделения).</summary>
    private bool FolderDetails(StackPanel p, string key)
    {
        var m = _doc.Model;
        var st = EvaluateSteps();
        void Status(WorkStep step)
        {
            var s = st[step];
            p.Children.Add(new TextBlock
            {
                Text = s.Text, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold,
                Foreground = s.Mark switch { Mark.Error => Palette.Error, Mark.Done => Palette.Ok, Mark.Warning => new SolidColorBrush(Palette.StressHigh), _ => Palette.TextDim },
            });
        }
        void Actions(params Button[] buttons)
        {
            var w = new WrapPanel();
            foreach (var b in buttons) w.Children.Add(b);
            p.Children.Add(w);
        }
        void Caption(string text) => DetailsCaption.Text = "Подробности: " + text;

        switch (key)
        {
            case RootModel:
                Caption("модель");
                Info(p, "Файл", _doc.FilePath ?? "не сохранён");
                Info(p, "Единицы", m.Units == UnitPreset.Mechanical ? "мм, Н, Н·м" : "м, кН, кН·м");
                Info(p, "Узлы / стержни", $"{m.Nodes.Count} / {m.Bars.Count}");
                Info(p, "Сечения / материалы", $"{m.Sections.Count} / {m.Materials.Count}");
                Info(p, "Опоры", m.Supports.Count.ToString());
                Info(p, "Загружения / сочет.", $"{m.LoadCases.Count} / {m.Combinations.Count}");
                return true;

            case RootAnalysis:
                Caption("статический расчёт");
                Status(WorkStep.Results);
                Info(p, "Метод", "МКЭ, стержни Эйлера–Бернулли");
                Info(p, "Запас устойч.", $"{m.Design.StabilitySafetyFactor:0.##}");
                p.Children.Add(Dim("Расчёт выполняется автоматически после каждого изменения модели."));
                return true;

            case GroupNodes or GroupBars:
                Caption(key == GroupNodes ? "узлы" : "стержни");
                Info(p, "Количество", (key == GroupNodes ? m.Nodes.Count : m.Bars.Count).ToString());
                Actions(Small("Таблица", () => ShowPanel(key == GroupNodes ? PanelKey.Nodes : PanelKey.Bars)),
                    Small(key == GroupNodes ? "Узел (N)" : "Стержень (B)", () => SetTool(key == GroupNodes ? Tool.Node : Tool.Bar)));
                return true;

            case GroupMaterials:
                Caption("материалы");
                foreach (var x in m.Materials)
                    Info(p, x.Name, $"E {Short(x.E / 1e9)} ГПа, σт {(x.YieldStrength > 0 ? Short(x.YieldStrength / 1e6) + " МПа" : "—")}");
                Actions(Small("Справочник…", AddCatalogMaterial));
                return true;

            case GroupCombos:
                Caption("сочетания");
                foreach (var c in m.Combinations) Info(p, c.Name, Formula(c));
                Actions(Small("Новое сочетание", AddCombination));
                return true;
        }

        if (key.StartsWith(PanelKey.CasePrefix) && int.TryParse(key[PanelKey.CasePrefix.Length..], out int caseId) &&
            _doc.Index.LoadCases.TryGetValue(caseId, out var lc))
        {
            Caption($"загружение {caseId}");
            Field(p, "Название", lc.Name, v => { if (!string.IsNullOrWhiteSpace(v)) _doc.Edit(mm => mm.LoadCases.First(c => c.Id == caseId).Name = v.Trim()); });
            Check(p, "Собственный вес (ρ·g·A)", lc.SelfWeight, v => _doc.Edit(mm => mm.LoadCases.First(c => c.Id == caseId).SelfWeight = v));
            Info(p, "Нагрузок", lc.Loads.Count.ToString());
            Info(p, "Активное", _doc.ActiveKey == caseId ? "да — новые нагрузки ставятся сюда" : "нет");
            Actions(Small("Удалить загружение", () => DeleteObject(key)));
            return true;
        }

        if (key.StartsWith(PanelKey.ComboPrefix) && int.TryParse(key[PanelKey.ComboPrefix.Length..], out int comboId) &&
            _doc.Index.Combinations.TryGetValue(comboId, out var combo))
        {
            Caption($"сочетание {comboId}");
            Field(p, "Название", combo.Name, v => { if (!string.IsNullOrWhiteSpace(v)) _doc.Edit(mm => mm.Combinations.First(c => c.Id == comboId).Name = v.Trim()); });
            Field(p, "Формула", Formula(combo), v =>
            {
                var terms = CombinationFormula.Parse(v);
                if (terms is null || terms.Count == 0 || terms.Any(t => !_doc.Index.LoadCases.ContainsKey(t.LoadCaseId)))
                    ShowMessage("Неверная формула: коэффициент*номер загружения через «+», например 1.1*1 + 1.2*2.", error: true);
                else _doc.Edit(mm => mm.Combinations.First(c => c.Id == comboId).Terms = terms);
            });
            p.Children.Add(Dim("Загружения: " + string.Join(", ", m.LoadCases.Select(l => $"{l.Id} — {l.Name}"))));
            Actions(Small("Удалить сочетание", () => DeleteObject(key)));
            return true;
        }

        if (!key.StartsWith(PanelKey.StepPrefix) || !Enum.TryParse<WorkStep>(key[PanelKey.StepPrefix.Length..], out var step)) return false;
        // Как называется папка в дереве (не вкладка ленты): «Решение», «Загружения»…
        Caption(step switch
        {
            WorkStep.Geometry => "геометрия", WorkStep.Sections => "сечения", WorkStep.Supports => "опоры",
            WorkStep.Loads => "загружения", WorkStep.Results => "решение", _ => "проверка",
        });
        Status(step);
        switch (step)
        {
            case WorkStep.Geometry:
                Actions(Small("Стержень (B)", () => SetTool(Tool.Bar)), Small("Узел", () => SetTool(Tool.Node)),
                    Small("Шарнир", () => SetTool(Tool.Hinge)), Small("Таблица узлов", () => ShowPanel(PanelKey.Nodes)));
                break;
            case WorkStep.Sections:
                foreach (var s in m.Sections)
                    Info(p, s.Name, $"A {Short(Ar.From(s.A))} {Ar.Label}, I {Short(In.From(s.I))} {In.Label}");
                p.Children.Add(Dim("Двойной щелчок по сечению — его параметры. Назначить стержням — выделите их на схеме."));
                break;
            case WorkStep.Supports:
                Actions(
                    Small("Шарнирно-неподвижная", () => SupportTool(SupportKind.Pinned)),
                    Small("Шарнирно-подвижная", () => SupportTool(SupportKind.Roller)),
                    Small("Заделка", () => SupportTool(SupportKind.Fixed)),
                    Small("Скользящая заделка", () => SupportTool(SupportKind.Slider)));
                p.Children.Add(Dim("Выберите тип и щёлкните по узлу. Наклон и пружины — двойной щелчок по опоре."));
                break;
            case WorkStep.Loads:
                Actions(
                    Small("Новое загружение", () => _doc.Edit(mm => mm.AddLoadCase($"Загружение {mm.LoadCases.Count + 1}"))),
                    Small("Сила в узле", () => SetTool(Tool.NodalLoad)), Small("На стержне", () => SetTool(Tool.PointLoad)),
                    Small("Распределённая", () => SetTool(Tool.DistributedLoad)), Small("Температура", () => SetTool(Tool.Temperature)),
                    Small("Смещение опоры", () => SetTool(Tool.Settlement)));
                break;
            case WorkStep.Results:
                if (_doc.ActiveResult is { } r)
                {
                    Info(p, "Показано", r.Name);
                    var sm = _doc.SummaryFor(r);
                    if (sm.Count > 0)
                    {
                        Info(p, $"|M|max, {Mo.Label}", Short(Mo.From(sm.Max(x => Math.Max(Math.Abs(x.M.Max), Math.Abs(x.M.Min))))));
                        Info(p, $"|N|max, {F.Label}", Short(F.From(sm.Max(x => Math.Max(Math.Abs(x.Start.N), Math.Abs(x.End.N))))));
                    }
                }
                Actions(Small("Эпюра M", () => SetView(ResultView.M)), Small("Q", () => SetView(ResultView.Q)), Small("N", () => SetView(ResultView.N)),
                    Small("Деформированная", () => SetView(ResultView.Deformed)));
                break;
            case WorkStep.Check:
                if (_doc.Strength.Where(s => s.Status != StrengthStatus.NoData).MaxBy(s => s.Utilization) is { } worst)
                    Info(p, "Макс. K прочн.", $"{worst.Utilization:F2} (стержень {worst.BarId})");
                if (_doc.Stability.Count > 0)
                    Info(p, "Мин. запас устойч.", $"{_doc.Stability.Min(s => s.CriticalFactor):F2}");
                break;
        }
        return true;
    }

    private void SupportTool(SupportKind kind)
    {
        _settings.SupportKind = kind;
        SetTool(Tool.Support);
    }

    private static string Formula(LoadCombination c) => CombinationFormula.Format(c);

    private static TextBlock Dim(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Palette.TextDim };
}
