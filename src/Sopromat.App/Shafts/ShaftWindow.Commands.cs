using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Sopromat.App.Tables;
using Sopromat.Core.Catalogs;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;
using static Sopromat.App.RibbonKit;

namespace Sopromat.App.Shafts;

/// <summary>Модуль «Вал»: команды ленты, файлы, отчёт, справка, клавиатура.</summary>
public sealed partial class ShaftWindow
{
    // ================= Команды =================

    private DataGrid? CurrentGrid => (Tables.SelectedItem as TabItem)?.Content is DockPanel dp ? dp.Children.OfType<DataGrid>().FirstOrDefault() : null;

    private void AddStep()
    {
        int after = StepsGrid.SelectedItem is StepRow r ? r.Index : _doc.Shaft.Steps.Count - 1;
        _doc.Edit(s =>
        {
            var last = s.Steps[Math.Max(after, 0)];
            s.Steps.Insert(after + 1, new ShaftStep(Math.Max(20 * mm, last.Length / 2), last.Diameter) { FilletRight = last.FilletRight });
        });
        Tables.SelectedIndex = TabSteps;
        StepsGrid.SelectedItem = _steps.ElementAtOrDefault(after + 1);
        ShowMessage("Ступень добавлена — задайте длину и диаметр в таблице.");
    }

    private void DeleteSelected()
    {
        var grid = CurrentGrid;
        if (grid is null) return;
        var idx = grid.SelectedItems.OfType<ShaftRow>().Select(r => r.Index).OrderByDescending(i => i).ToList();
        if (idx.Count == 0) { ShowMessage("Выберите строки в таблице.", error: true); return; }
        if (grid == StepsGrid && idx.Count >= _doc.Shaft.Steps.Count) { ShowMessage("У вала должна остаться хотя бы одна ступень.", error: true); return; }
        _doc.Edit(s =>
        {
            foreach (int i in idx)
            {
                if (grid == StepsGrid) s.Steps.RemoveAt(i);
                else if (grid == _jointsGrid) s.Joints.RemoveAt(i);
                else if (grid == _bearingsGrid) s.Bearings.RemoveAt(i);
                else if (grid == _loadsGrid) s.Loads.RemoveAt(i);
            }
        });
    }

    private async Task AddJoint(JointKind kind)
    {
        var s = _doc.Shaft;
        var steps = s.Steps.Select((st, i) => $"Ступень {i + 1}: ⌀{st.Diameter / mm:0.#} × {st.Length / mm:0.#} мм (x = {s.StepStart(i) / mm:0.#})").ToList();
        int pre = StepsGrid.SelectedItem is StepRow r ? r.Index : s.Steps.IndexOf(s.Steps.MaxBy(x => x.Length)!);
        int k = await Dialogs.Choose(this, ShaftAnalysis.JointName(kind), "На какой ступени:", steps, pre);
        if (k < 0) return;
        var step = s.Steps[k];
        double a = s.StepStart(k), d = step.Diameter / mm, len = step.Length;
        var j = new ShaftJoint { Kind = kind };
        switch (kind)
        {
            case JointKind.Keyway:
                var (b, _, t1) = ShaftStandards.Key(d);
                j.Width = b * mm; j.Depth = t1 * mm;
                j.Length = Math.Max(len - 10 * mm, len * 0.7); j.Start = a + (len - j.Length) / 2;
                break;
            case JointKind.StraightSpline or JointKind.InvoluteSpline:
                j.Depth = Math.Round(d * 0.06 * 2) / 2 * mm; j.Start = a; j.Length = len;
                break;
            case JointKind.PressFit:
                j.Start = a; j.Length = len;
                break;
            default:
                j.Width = (d < 30 ? 1.3 : d < 50 ? 1.9 : 2.2) * mm; j.Depth = Math.Max(0.5, Math.Round(d * 0.035 * 10) / 10) * mm;
                j.Start = Math.Max(a, a + len - j.Width - 2 * mm);   // у правого края ступени, но в её пределах
                break;
        }
        _doc.Edit(x => x.Joints.Add(j));
        Tables.SelectedIndex = TabJoints;
        _jointsGrid.SelectedItem = _joints.LastOrDefault();
        ShowMessage($"{ShaftAnalysis.JointName(kind)} добавлен(а) на ступень {k + 1}" +
                    (kind == JointKind.Keyway ? $": {j.Width / mm:0.#}×{j.Depth / mm:0.#} мм по ГОСТ 23360." : ".") + " Размеры и положение — в таблице «Соединения».");
    }

    private async void AddBearing()
    {
        var items = BearingRow.Catalog().Prepend("— без каталога (задать C, C0 в таблице) —").ToList();
        int k = await Dialogs.Choose(this, "Подшипник", "Шариковые радиальные 200 и 300, радиально-упорные 36200 и 46200, конические 7200 (поиск — по обозначению или «⌀55» → «d55»). Уточняйте C, C0 по каталогу:", items);
        if (k < 0) return;
        var size = k == 0 ? null : ShaftStandards.Bearings.OrderBy(b => b.D).ThenBy(b => b.Designation).ElementAt(k - 1);
        // Опору ставим на ступень с диаметром подшипника, если такая есть.
        var s0 = _doc.Shaft;
        int stepIdx = size is null ? -1 : s0.Steps.FindIndex(st => Math.Abs(st.Diameter - size.D * mm) < 1e-6);
        double x = stepIdx >= 0 ? s0.StepStart(stepIdx) + s0.Steps[stepIdx].Length / 2 : s0.Length / 2;
        _doc.Edit(s => s.Bearings.Add(new ShaftBearing
        {
            X = x, Axial = s.Bearings.Count == 0, Designation = size?.Designation ?? "",
            Kind = size?.Kind ?? BearingKind.BallRadial, C = size?.C ?? 0, C0 = size?.C0 ?? 0,
        }));
        Tables.SelectedIndex = TabBearings;
        _bearingsGrid.SelectedItem = _bearings.LastOrDefault();
        ShowMessage("Опора добавлена — уточните x в таблице «Опоры».");
    }

    private void AddLoad()
    {
        _doc.Edit(s => s.Loads.Add(new ShaftLoad { X = s.Length / 2 }));
        Tables.SelectedIndex = TabLoads;
        _loadsGrid.SelectedItem = _loads.LastOrDefault();
        ShowMessage("Нагрузка добавлена — задайте x и значения в таблице «Нагрузки».");
    }

    /// <summary>Силы в зацеплении цилиндрической передачи по моменту и делительному диаметру.</summary>
    private async Task AddGear()
    {
        var r = await Dialogs.Form(this, "Зубчатое колесо",
            "Ft = 2T/d, Fr = Ft·tg α / cos β, Fa = Ft·tg β, момент от осевой силы Fa·d/2 — в плоскости Fr. Окружная сила — в горизонтальной плоскости, радиальная — к оси вала.",
            new[]
            {
                new Dialogs.FormField("Положение x, мм", (_doc.Shaft.Length / 2 / mm).ToString("0", Culture)),
                new Dialogs.FormField("Делительный диаметр d, мм", "200"),
                new Dialogs.FormField("Крутящий момент T, Н·м", "300"),
                new Dialogs.FormField("Угол наклона зуба β, °", "0"),
                new Dialogs.FormField("Угол зацепления α, °", "20"),
                new Dialogs.FormField("Модуль m, мм (для прогиба под колесом)", "2.5"),
                new Dialogs.FormField("Масса колеса, кг (для резонанса)", "0"),
            },
            new[]
            {
                new Dialogs.FormChoice("Колесо", new[] { "ведомое — момент подводится к валу", "ведущее — момент снимается с вала" }, 0),
                new Dialogs.FormChoice("Зацепление", new[] { "сверху (Fr вниз)", "снизу (Fr вверх)" }, 0),
            });
        if (r is null) return;
        var v = new double[7];
        for (int i = 0; i < 7; i++)
            if (!TryParse(r.Values[i], out v[i])) { ShowMessage("Неверные параметры колеса.", error: true); return; }
        double x = v[0] * mm, d = v[1] * mm, T = v[2], beta = v[3] * Math.PI / 180, alpha = v[4] * Math.PI / 180;
        if (!(d > 0) || !(T > 0)) { ShowMessage("Диаметр и момент должны быть положительными.", error: true); return; }
        double ft = 2 * T / d, fr = ft * Math.Tan(alpha) / Math.Cos(beta), fa = ft * Math.Tan(beta);
        int up = r.Choices[1] == 0 ? -1 : 1;
        var load = new ShaftLoad
        {
            X = x, Fh = ft, Fv = up * fr, Fa = fa, Mv = fa * d / 2 * -up, T = r.Choices[0] == 0 ? T : -T,
            Module = Math.Max(v[5], 0) * mm, Mass = Math.Max(v[6], 0),
            Note = $"колесо d = {v[1]:0}",
        };
        _doc.Edit(s => s.Loads.Add(load));
        Tables.SelectedIndex = TabLoads;
        _loadsGrid.SelectedItem = _loads.LastOrDefault();
        ShowMessage($"Колесо: Ft = {ft:0} Н, Fr = {fr:0} Н, Fa = {fa:0} Н, T = {T:0} Н·м. Не забудьте противоположный момент (муфта, шкив) — сумма T должна быть 0.");
    }

    private async Task PickMaterial()
    {
        var items = Catalog.Materials.Select(x => $"{x.Name}   σт = {x.YieldStrength / 1e6:0} МПа, σв = {x.UltimateStrength / 1e6:0} МПа").ToList();
        int k = await Dialogs.Choose(this, "Материал вала", "Типовые значения; уточняйте по сертификату:", items);
        if (k < 0) return;
        _doc.Edit(s => s.Material = Catalog.Materials[k].Clone());
    }

    // ---- Файлы ----

    private static readonly FilePickerFileType ShaftType = new("Вал Sopromat") { Patterns = new[] { "*" + ShaftFile.Extension } };

    private async Task<bool> ConfirmDiscard()
    {
        if (!_doc.IsDirty) return true;
        int k = await Dialogs.Ask(this, "Вал изменён", "Сохранить изменения?", "Сохранить", "Не сохранять", "Отмена");
        return k switch { 0 => await SaveShaft(false), 1 => true, _ => false };
    }

    private async Task NewShaft()
    {
        if (await ConfirmDiscard()) _doc.Replace(ShaftDocument.Empty(), null);
    }

    private async Task LoadExample()
    {
        if (await ConfirmDiscard()) _doc.Replace(ShaftFile.GearboxShaft(), null);
    }

    private async Task OpenShaft()
    {
        if (!await ConfirmDiscard()) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Открыть вал", FileTypeFilter = new[] { ShaftType } });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        try { _doc.Open(path); RecentFiles.Add(path); }
        catch (Exception ex) when (ex is ProjectFormatException or IOException or UnauthorizedAccessException) { ShowMessage(ex.Message, error: true); }
    }

    /// <summary>Последний файл: вал — в этом окне, схема — в главном окне программы.</summary>
    private async Task OpenRecent(string path)
    {
        if (!path.EndsWith(ShaftFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            var main = (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;
            if (main is null) { ShowMessage("Схемы открываются в главном окне программы.", error: true); return; }
            main.Activate();
            main.OpenFile(path);
            return;
        }
        if (!await ConfirmDiscard()) return;
        try { _doc.Open(path); RecentFiles.Add(path); }
        catch (Exception ex) when (ex is ProjectFormatException or IOException or UnauthorizedAccessException) { ShowMessage(ex.Message, error: true); }
    }

    private async Task<bool> SaveShaft(bool ask)
    {
        string? path = ask ? null : _doc.FilePath;
        if (path is null)
        {
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить вал", DefaultExtension = "shaft.json", SuggestedFileName = "Вал" + ShaftFile.Extension, FileTypeChoices = new[] { ShaftType },
            });
            path = f?.TryGetLocalPath();
            if (path is null) return false;
        }
        try { _doc.Save(path); RecentFiles.Add(path); ShowMessage("Сохранено: " + path); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowMessage("Не удалось сохранить: " + ex.Message, error: true); return false; }
    }

    private async Task ExportPdf()
    {
        if (_doc.Result is null) { ShowMessage("Нет результатов: " + _doc.Error, error: true); return; }
        var (ok, stamp) = await Report.ReportOptions.AskAsync(this, $"{_doc.Shaft.Name}. Расчёт на прочность");
        if (!ok) return;
        var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Отчёт PDF", DefaultExtension = "pdf", SuggestedFileName = _doc.Shaft.Name + ".pdf",
            FileTypeChoices = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } },
        });
        if (f?.TryGetLocalPath() is not { } path) return;
        try
        {
            using (var stream = File.Create(path)) ShaftReport.Write(stream, _doc, stamp);
            ShowMessage("Отчёт сохранён: " + path);
        }
        catch (Exception ex) { ShowMessage("Не удалось сохранить отчёт: " + ex.Message, error: true); }
    }

    private async Task Help() => await Dialogs.Info(this, "Модуль «Вал»", """
        Порядок работы
        1. Ступени — таблица «Ступени»: длина, диаметр, отверстие; галтель — радиус перехода к следующей ступени,
           фаски — на торцах. Кнопка «Ступень» добавляет ступень после выбранной.
        2. Соединения — «Шпонка», «Шлицы», «Посадка», «Канавка»: выберите ступень, размеры подставятся
           (шпонка — по ГОСТ 23360), уточните в таблице «Соединения».
        3. Опоры — подшипники; одна опора воспринимает осевую силу (отметка «Осевая»).
        4. Нагрузки — «Колесо» считает силы в зацеплении; остальное — строкой в таблице «Нагрузки».
           Fв — вертикальная плоскость (вниз — минус), Fг — горизонтальная, Fa — осевая;
           T — крутящий момент: подводимый «+», снимаемый «−», сумма должна быть равна 0.
        5. Материал и запасы — σт, σв, пределы выносливости, [S], шероховатость, упрочнение.

        Расчёт
        Изгиб в двух плоскостях — методом перемещений, M = √(Mв² + Mг²); кручение — по равновесию.
        Статика: σэкв = √(σ² + 4τ²) по III теории (номинальные напряжения) ≤ [σ] = σт / n.
        Выносливость (ГОСТ 25.504): изгиб — симметричный цикл, кручение — отнулевой;
          KσD = (Kσ/Kd + 1/KF − 1)/Kv,  Sσ = σ−1 / (KσD·σa + ψσ·σm),  Sτ = τ−1 / (KτD·τa + ψτ·τm),
          S = Sσ·Sτ / √(Sσ² + Sτ²) ≥ [S].
        Концентраторы: галтель — ασ, ατ по Петерсону и K = 1 + q(α − 1);
          шпоночный паз, шлицы — табличные Kσ, Kτ (Дунаев, Леликов) по σв, паз уменьшает W и Wp;
          посадка с натягом — Kσ/Kd по диаметру и σв (масштаб учтён, отмечено «*»);
          канавка под стопорное кольцо — Kσ = 5, Kτ = 3 (оценка сверху).
        В каждом сечении берётся свой концентратор; если их несколько в одном месте — проверяется каждый.

        Соединения: шпонка — σсм = 2T/(d·lp·(h − t1)) и τср = 2T/(d·b·lp), lp = l − b для паза концевой фрезой;
          шлицы — σсм = 2T/(0.75·z·h·l·dср); посадка — p = K·√(Ft² + Fa²)/(π·d·l·f), натяг по Ляме + поправка на шероховатость.
        Подшипники: P = (X·Fr + Y·Fa)·Kб, X, Y — по Fa/C0 и e; L10 = (C/P)^p, Lh = 10⁶·L10/(60·n); угол поворота ≤ [θ].
        Жёсткость: прогиб в пролёте ≤ [f]/l·l, под колесом ≤ 0.01·m; φ0 = T/(G·Ip) ≤ [φ0].
        Колебания: первая критическая частота по Рэлею (прогиб от веса вала и масс деталей, опоры жёсткие);
          рабочая частота должна быть вне 0.7…1.3·nкр.

        Схема: курсор показывает значения в сечении. Щелчок выбирает элемент открытой вкладки —
        ступень, соединение, опору или нагрузку (строка подсвечивается и на чертеже), на вкладках результатов —
        расчётное сечение. «Файл» → «Последние» — недавние схемы и валы.
        """);

    // ================= Прочее =================

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        bool inText = FocusManager?.GetFocusedElement() is TextBox;
        if (e.KeyModifiers.HasFlag(CommandModifier))
        {
            switch (e.Key)
            {
                case Key.Z when !inText: _doc.Undo(); break;
                case Key.Y when !inText: _doc.Redo(); break;
                case Key.S: _ = SaveShaft(false); break;
                case Key.O: _ = OpenShaft(); break;
                case Key.N: _ = NewShaft(); break;
                default: return;
            }
            e.Handled = true;
        }
        else if (e.Key == Key.F1) { _ = Help(); e.Handled = true; }
        else if (e.Key is Key.Delete or Key.Back && !inText && FocusManager?.GetFocusedElement() is Visual v && v.FindAncestorOfType<DataGrid>(includeSelf: true) is not null)
        {
            DeleteSelected();
            e.Handled = true;
        }
    }

    private bool _forceClose;

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_forceClose || !_doc.IsDirty) return;
        e.Cancel = true;
        if (await ConfirmDiscard()) { _forceClose = true; Close(); }
    }

    private void ShowMessage(string text, bool error = false)
    {
        _status.Text = text;
        _status.Foreground = error ? Palette.Error : Palette.Text;
    }
}
