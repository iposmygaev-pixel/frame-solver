using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Sopromat.App.Editor;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>Главное окно: групповые операции (массив, зеркало, перемещение) и панель свойств выделенного.</summary>
public partial class MainWindow
{
    // ================= Групповые операции =================

    private bool RequireSelection()
    {
        if (_doc.SelectionCount > 0) return true;
        ShowMessage("Сначала выделите узлы и стержни: щелчок, рамка (слева направо — внутри, справа налево — касание), Shift — добавить.", error: true);
        return false;
    }

    private (double minX, double minY, double maxX, double maxY) SelectionBounds()
    {
        var ids = _doc.Model.NodesOf(_doc.SelectedNodes, _doc.SelectedBars);
        var nodes = _doc.Model.Nodes.Where(n => ids.Contains(n.Id)).ToList();
        return (nodes.Min(n => n.X), nodes.Min(n => n.Y), nodes.Max(n => n.X), nodes.Max(n => n.Y));
    }

    private static string N(double v) => v.ToString("0.###", Culture);

    private static Dialogs.FormCheck[] CopyChecks() =>
        new[] { new Dialogs.FormCheck("Копировать нагрузки (все загружения)", true), new Dialogs.FormCheck("Копировать опоры", true) };

    private const int MaxArrayCopies = 500;

    private async void ArrayCommand()
    {
        if (!RequireSelection()) return;
        var (minX, minY, maxX, maxY) = SelectionBounds();
        double width = maxX - minX;
        var r = await Dialogs.Form(this, "Массив", "Копии выделенных узлов и стержней со сдвигом. Совпадающие узлы сливаются — соседние пролёты получают общие стойки.",
            new[] { new Dialogs.FormField($"Сдвиг по X, {L.Label}", N(L.From(width > 0 ? width : L.To(Current.DefaultGridStep * 10)))), new Dialogs.FormField($"Сдвиг по Y, {L.Label}", "0"), new Dialogs.FormField("Число копий", "1") },
            checks: CopyChecks());
        if (r is null) return;
        if (!TryParse(r.Values[0], out double dx) || !TryParse(r.Values[1], out double dy) ||
            !int.TryParse(r.Values[2], out int count) || count is < 1 or > MaxArrayCopies)
        {
            ShowMessage($"Неверные параметры массива (число копий — от 1 до {MaxArrayCopies}).", error: true);
            return;
        }
        dx = L.To(dx); dy = L.To(dy);
        CopyResult? created = null;
        var nodes = _doc.SelectedNodes.ToList(); var bars = _doc.SelectedBars.ToList();
        _doc.Edit(m => created = m.Array(nodes, bars, dx, dy, count, new CopyOptions(r.Checks[0], r.Checks[1])));
        if (created is not null)
        {
            _doc.SelectGroup(created.Nodes, created.Bars);
            ShowMessage($"Создано: узлов {created.Nodes.Count}, стержней {created.Bars.Count}.");
        }
    }

    private async void MirrorCommand()
    {
        if (!RequireSelection()) return;
        var (_, _, maxX, _) = SelectionBounds();
        var r = await Dialogs.Form(this, "Зеркало", "Зеркальная копия выделенного. Нагрузки и наклонные опоры отражаются вместе с геометрией.",
            new[] { new Dialogs.FormField($"Положение оси, {L.Label}", N(L.From(maxX))) },
            new[] { new Dialogs.FormChoice("Ось", new[] { "Вертикальная (x = …)", "Горизонтальная (y = …)" }, 0) },
            CopyChecks());
        if (r is null) return;
        if (!TryParse(r.Values[0], out double c)) { ShowMessage("Неверное положение оси.", error: true); return; }
        c = L.To(c);
        var axis = r.Choices[0] == 1 ? MirrorAxis.Horizontal : MirrorAxis.Vertical;
        CopyResult? created = null;
        var nodes = _doc.SelectedNodes.ToList(); var bars = _doc.SelectedBars.ToList();
        _doc.Edit(m => created = m.Mirror(nodes, bars, axis, c, new CopyOptions(r.Checks[0], r.Checks[1])));
        if (created is not null)
        {
            _doc.SelectGroup(created.Nodes, created.Bars);
            ShowMessage($"Создано: узлов {created.Nodes.Count}, стержней {created.Bars.Count}.");
        }
    }

    private async void MoveCommand()
    {
        if (!RequireSelection()) return;
        var r = await Dialogs.Form(this, "Переместить", "Перемещает выделенные узлы (и концы выделенных стержней).",
            new[] { new Dialogs.FormField($"Сдвиг по X, {L.Label}", "0"), new Dialogs.FormField($"Сдвиг по Y, {L.Label}", "0") });
        if (r is null) return;
        if (!TryParse(r.Values[0], out double dx) || !TryParse(r.Values[1], out double dy)) { ShowMessage("Неверный сдвиг.", error: true); return; }
        dx = L.To(dx); dy = L.To(dy);
        bool moved = false;
        var nodes = _doc.SelectedNodes.ToList(); var bars = _doc.SelectedBars.ToList();
        _doc.Edit(m => moved = m.Move(nodes, bars, dx, dy));
        if (!moved) ShowMessage("Перемещение отменено: узел попал бы в существующий узел.", error: true);
    }

    /// <summary>Назначить сечение, материал, μ или шарниры всем выделенным стержням.</summary>
    private void ForSelectedBars(Action<Bar> change)
    {
        var ids = _doc.SelectedBars.ToHashSet();
        if (ids.Count == 0) { ShowMessage("Среди выделенного нет стержней.", error: true); return; }
        _doc.Edit(m => { foreach (var b in m.Bars.Where(b => ids.Contains(b.Id))) change(b); });
    }

    // ================= Панель свойств =================

    private void RefreshProperties()
    {
        // Не перестраиваем панель, пока в ней идёт ввод — иначе пропадёт набираемое значение.
        if ((FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<ScrollViewer>() == PropertiesPanel) return;
        var p = new StackPanel { Spacing = 4, Margin = new Thickness(6, 4) };
        PropertiesPanel.Content = p;
        var m = _doc.Model;

        if (_doc.SelectionCount == 0 && SelectedTreeKey is { } treeKey && FolderDetails(p, treeKey)) return;
        DetailsCaption.Text = _doc.SelectionCount switch
        {
            0 => "Подробности",
            1 => "Подробности: " + _doc.Selected switch
            {
                Selection.NodeSel n => $"узел {n.Id}", Selection.BarSel b => $"стержень {b.Id}", Selection.LoadSel => "нагрузка", _ => "",
            },
            _ => "Подробности: группа",
        };
        if (_doc.Selected is Selection.LoadSel ls && m.LoadCases.FirstOrDefault(c => c.Id == ls.CaseId) is { } lc && ls.Index < lc.Loads.Count)
        {
            Header(p, "Нагрузка");
            Info(p, "Загружение", lc.Name);
            Info(p, "Вид", lc.Loads[ls.Index] switch
            {
                NodalLoad nl => $"в узле {nl.NodeId}: Fx {Short(F.From(nl.Fx))}, Fy {Short(F.From(nl.Fy))} {F.Label}, M {Short(Mo.From(nl.Mz))} {Mo.Label}",
                BarPointLoad bp => $"на стержне {bp.BarId}, a = {Short(L.From(bp.Position))} {L.Label}: Fx {Short(F.From(bp.Fx))}, Fy {Short(F.From(bp.Fy))} {F.Label}",
                BarDistributedLoad d => $"на стержне {d.BarId}: q {Short(Q.From(d.Q1))}…{Short(Q.From(d.Q2))} {Q.Label}",
                BarTemperatureLoad t => $"температура стержня {t.BarId}: ΔT {Short(t.DeltaT)}°, ΔTy {Short(t.Gradient)}°",
                SupportDisplacement sd => $"смещение опоры {sd.NodeId}: Δx {Short(sd.Dx / mm)}, Δy {Short(sd.Dy / mm)} мм, φ {Short(sd.Rz * 1e3)} мрад",
                _ => "",
            });
            var sel = _doc.Selected;
            p.Children.Add(new WrapPanel
            {
                Children = { Small("Изменить…", () => _ = EditSelection(sel)), Small("Удалить", _doc.DeleteSelected) },
            });
            p.Children.Add(new TextBlock { Text = "Двойной щелчок по нагрузке на схеме или в дереве слева — окно параметров.", TextWrapping = TextWrapping.Wrap, Foreground = Palette.TextDim });
            return;
        }

        if (_doc.SelectionCount == 0)
        {
            p.Children.Add(new TextBlock
            {
                Text = "Выделите объект на схеме: щелчок; рамка слева направо — объекты внутри, справа налево — задетые; Shift — добавить или убрать.",
                TextWrapping = TextWrapping.Wrap, Foreground = Palette.TextDim,
            });
            return;
        }

        if (_doc.Selected is Selection.NodeSel ns && _doc.Index.Nodes.TryGetValue(ns.Id, out var node))
        {
            Header(p, $"Узел {node.Id}");
            Field(p, $"X, {L.Label}", N(L.From(node.X)), v => { if (TryParse(v, out var x)) _doc.Edit(mm => mm.Nodes.First(n => n.Id == node.Id).X = L.To(x)); });
            Field(p, $"Y, {L.Label}", N(L.From(node.Y)), v => { if (TryParse(v, out var y)) _doc.Edit(mm => mm.Nodes.First(n => n.Id == node.Id).Y = L.To(y)); });
            var support = _doc.Index.SupportsByNode.GetValueOrDefault(node.Id);
            var kinds = new[] { "Нет", "Шарнирно-неподвижная", "Шарнирно-подвижная", "Заделка", "Скользящая заделка" };
            int current = support is null ? 0 : Array.IndexOf(Tables.SupportNames.Kinds, Tables.SupportNames.KindName(support)) + 1;
            Choice(p, "Опора", kinds, Math.Max(0, current), i => _doc.Edit(mm =>
            {
                double angle = mm.Supports.FirstOrDefault(s => s.NodeId == node.Id)?.Angle ?? 0;
                if (i == 0) mm.RemoveSupport(node.Id);
                else mm.SetSupport(ToolSettings.MakeSupport((SupportKind)(i - 1), node.Id, angle));
            }));
            if (support is not null)
                Field(p, "Угол опоры, °", N(support.Angle), v => { if (TryParse(v, out var a)) _doc.Edit(mm => mm.Supports.First(s => s.NodeId == node.Id).Angle = a); });
            if (_doc.ActiveResult?.Displacements.GetValueOrDefault(node.Id) is { } d)
                Info(p, "Перемещения", $"ux {Short(d.Ux / mm)}, uy {Short(d.Uy / mm)} мм, φ {Short(d.Rz * 1e3)} мрад");
            Commands(p);
            return;
        }

        if (_doc.Selected is Selection.BarSel bs && _doc.Index.Bars.TryGetValue(bs.Id, out var bar))
        {
            Header(p, $"Стержень {bar.Id}");
            Info(p, "Узлы", $"{bar.StartNodeId} → {bar.EndNodeId},  L = {Short(L.From(_doc.Index.Length(bar)))} {L.Label}");
            BarFields(p, bar.SectionId, bar.MaterialId, N(bar.BucklingFactor));
            Check(p, "Шарнир в начале", bar.StartHinge, v => ForSelectedBars(b => b.StartHinge = v));
            Check(p, "Шарнир в конце", bar.EndHinge, v => ForSelectedBars(b => b.EndHinge = v));
            if (_doc.ActiveResult is { } r && r.Bars.ContainsKey(bar.Id))
            {
                var sm = _doc.SummaryFor(r).FirstOrDefault(x => x.BarId == bar.Id);
                if (sm is not null)
                {
                    Info(p, $"N, {F.Label}", $"{Short(F.From(sm.Start.N))} … {Short(F.From(sm.End.N))}");
                    Info(p, $"M, {Mo.Label}", $"max {Short(Mo.From(sm.M.Max))}, min {Short(Mo.From(sm.M.Min))}");
                }
            }
            if (_doc.Strength.FirstOrDefault(x => x.BarId == bar.Id) is { Status: not Core.Design.StrengthStatus.NoData } st)
                Info(p, "Прочность", $"σ = {Short(st.SigmaMax / MPa)} МПа, K = {st.Utilization:F2}");
            if (_doc.BucklingOf(bar.Id) is { Status: not Core.Design.BucklingStatus.NotCompressed } bk)
                Info(p, "Устойчивость", $"λ = {bk.Slenderness:F0}, nу = {bk.Safety:F2}");
            Commands(p);
            return;
        }

        // Группа
        Header(p, $"Выделено: узлов {_doc.SelectedNodes.Count}, стержней {_doc.SelectedBars.Count}");
        if (_doc.SelectedBars.Count > 0)
        {
            BarFields(p, null, null, "");
            p.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 4,
                Children =
                {
                    Small("Шарниры по концам", () => ForSelectedBars(b => { b.StartHinge = true; b.EndHinge = true; })),
                    Small("Жёсткие концы", () => ForSelectedBars(b => { b.StartHinge = false; b.EndHinge = false; })),
                },
            });
        }
        Commands(p);
    }

    /// <summary>Сечение, материал, μ — для одного стержня или группы (null — «не менять»).</summary>
    private void BarFields(StackPanel p, int? sectionId, int? materialId, string mu)
    {
        var m = _doc.Model;
        string keep = "— не менять —";
        var sections = m.Sections.Select(s => $"{s.Id}: {s.Name}").ToList();
        var materials = m.Materials.Select(s => $"{s.Id}: {s.Name}").ToList();
        if (sectionId is null) { sections.Insert(0, keep); materials.Insert(0, keep); }
        int si = sectionId is { } sid ? m.Sections.FindIndex(s => s.Id == sid) : 0;
        int mi = materialId is { } mid ? m.Materials.FindIndex(s => s.Id == mid) : 0;
        int offset = sectionId is null ? 1 : 0;
        Choice(p, "Сечение", sections, si, i => { if (i - offset >= 0) { int id = m.Sections[i - offset].Id; ForSelectedBars(b => b.SectionId = id); } });
        Choice(p, "Материал", materials, mi, i => { if (i - offset >= 0) { int id = m.Materials[i - offset].Id; ForSelectedBars(b => b.MaterialId = id); } });
        Field(p, "μ", mu, v => { if (TryParse(v, out var x) && x > 0) ForSelectedBars(b => b.BucklingFactor = x); });
    }

    private void Commands(StackPanel p)
    {
        p.Children.Add(new Border { Height = 1, Background = Palette.Separator, Margin = new Thickness(0, 4) });
        var sel = _doc.SelectionCount == 1 ? _doc.Selected : null;
        p.Children.Add(new WrapPanel
        {
            Children =
            {
                Small("Параметры…", () => { if (sel is not null) _ = EditSelection(sel); }),
                Small("Массив…", ArrayCommand), Small("Зеркало…", MirrorCommand),
                Small("Переместить…", MoveCommand), Small("Удалить", _doc.DeleteSelected),
            },
        });
    }

    private static void Header(StackPanel p, string text) =>
        p.Children.Add(new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 4) });

    private static void Info(StackPanel p, string label, string value) =>
        p.Children.Add(Line(label, new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }));

    private static void Field(StackPanel p, string label, string value, Action<string> commit)
    {
        var box = new TextBox { Text = value };
        string last = value;
        void Commit()
        {
            if (box.Text == last) return;
            last = box.Text ?? "";
            commit(last);
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        p.Children.Add(Line(label, box));
    }

    private static void Choice(StackPanel p, string label, IReadOnlyList<string> items, int index, Action<int> set)
    {
        var box = new ComboBox { ItemsSource = items, SelectedIndex = index, HorizontalAlignment = HorizontalAlignment.Stretch };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0 && box.SelectedIndex != index) set(box.SelectedIndex); };
        p.Children.Add(Line(label, box));
    }

    private static void Check(StackPanel p, string label, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = label, IsChecked = value };
        box.IsCheckedChanged += (_, _) => set(box.IsChecked == true);
        p.Children.Add(box);
    }

    private static Button Small(string text, Action action)
    {
        var b = new Button { Content = text, Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 4, 4) };
        b.Click += (_, _) => action();
        return b;
    }

    private static Control Line(string label, Control editor)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("100,*") };
        var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.TextDim };
        Grid.SetColumn(editor, 1);
        g.Children.Add(t); g.Children.Add(editor);
        return g;
    }
}
