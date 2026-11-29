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

    /// <summary>Номер ступени, выбранной в дереве (−1 — не выбрана).</summary>
    private int SelectedStep => Index(_outline.SelectedKey ?? "", StepPrefix);

    private void AddStep()
    {
        int after = SelectedStep >= 0 ? SelectedStep : _doc.Shaft.Steps.Count - 1;
        _doc.Edit(s =>
        {
            var last = s.Steps[Math.Max(after, 0)];
            s.Steps.Insert(after + 1, new ShaftStep(Math.Max(20 * mm, last.Length / 2), last.Diameter) { FilletRight = last.FilletRight });
        });
        _outline.Select(StepPrefix + (after + 1), silent: false);
        ShowMessage("Ступень добавлена — задайте длину и диаметр в «Подробностях».");
    }

    private void DeleteSelected()
    {
        if (_outline.SelectedKey is { } key && Deletable(key)) DeleteItem(key);
        else ShowMessage("Выберите в дереве ступень, соединение, опору или нагрузку.", error: true);
    }

    private async Task AddJoint(JointKind kind)
    {
        var s = _doc.Shaft;
        var steps = s.Steps.Select((st, i) => $"Ступень {i + 1}: ⌀{st.Diameter / mm:0.#} × {st.Length / mm:0.#} мм (x = {s.StepStart(i) / mm:0.#})").ToList();
        int pre = SelectedStep >= 0 ? SelectedStep : s.Steps.IndexOf(s.Steps.MaxBy(x => x.Length)!);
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
        _outline.Select(JointPrefix + (_doc.Shaft.Joints.Count - 1), silent: false);
        ShowMessage($"{ShaftAnalysis.JointName(kind)} добавлен(а) на ступень {k + 1}" +
                    (kind == JointKind.Keyway ? $": {j.Width / mm:0.#}×{j.Depth / mm:0.#} мм по ГОСТ 23360." : ".") + " Размеры и положение — в «Подробностях».");
    }

    private async void AddBearing()
    {
        var items = ShaftNames.Catalog().Prepend("— без каталога (задать C, C0 в «Подробностях») —").ToList();
        int k = await Dialogs.Choose(this, "Подшипник", "Шариковые радиальные 200 и 300, радиально-упорные 36200 и 46200, конические 7200 (поиск — по обозначению или «⌀55» → «d55»). Уточняйте C, C0 по каталогу:", items);
        if (k < 0) return;
        var size = k == 0 ? null : ShaftNames.CatalogSizes[k - 1];
        // Опору ставим на ступень с диаметром подшипника, если такая есть.
        var s0 = _doc.Shaft;
        int stepIdx = size is null ? -1 : s0.Steps.FindIndex(st => Math.Abs(st.Diameter - size.D * mm) < 1e-6);
        double x = stepIdx >= 0 ? s0.StepStart(stepIdx) + s0.Steps[stepIdx].Length / 2 : s0.Length / 2;
        _doc.Edit(s => s.Bearings.Add(new ShaftBearing
        {
            X = x, Axial = s.Bearings.Count == 0, Designation = size?.Designation ?? "",
            Kind = size?.Kind ?? BearingKind.BallRadial, C = size?.C ?? 0, C0 = size?.C0 ?? 0,
        }));
        _outline.Select(BearingPrefix + (_doc.Shaft.Bearings.Count - 1), silent: false);
        ShowMessage("Опора добавлена — уточните x в «Подробностях».");
    }

    private void AddLoad()
    {
        _doc.Edit(s => s.Loads.Add(new ShaftLoad { X = s.Length / 2 }));
        _outline.Select(LoadPrefix + (_doc.Shaft.Loads.Count - 1), silent: false);
        ShowMessage("Нагрузка добавлена — задайте x и значения в «Подробностях».");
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

    private async Task ExportDxf()
    {
        if (_doc.Shaft.Steps.Count == 0) { ShowMessage("У вала нет ступеней.", error: true); return; }
        var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Эскиз вала DXF", DefaultExtension = "dxf", SuggestedFileName = _doc.Shaft.Name + ".dxf",
            FileTypeChoices = new[] { new FilePickerFileType("DXF (AutoCAD R12)") { Patterns = new[] { "*.dxf" } } },
        });
        if (f?.TryGetLocalPath() is not { } path) return;
        try
        {
            ShaftDxf.Save(_doc.Shaft, path, _doc.Result);
            ShowMessage("Эскиз сохранён: " + path + (_doc.Result is null ? " (без посадок — расчёт не выполнен)" : ""));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowMessage("Не удалось сохранить эскиз: " + ex.Message, error: true); }
    }

    private async Task Help() => await Dialogs.Info(this, "Модуль «Вал»", """
        Порядок работы
        1. Ступени — таблица «Ступени»: длина, диаметр, отверстие; галтель — радиус перехода к следующей ступени,
           фаски — на торцах. Кнопка «Ступень» добавляет ступень после выбранной.
        2. Соединения — «Шпонка», «Шлицы», «Посадка», «Канавка»: выберите ступень, размеры подставятся
           (шпонка — по ГОСТ 23360), уточните в таблице «Соединения».
        3. Опоры — подшипники; одна опора воспринимает осевую силу (отметка «Осевая»).
        4. Нагрузки — «Передача»: цилиндрическое и коническое колесо, червячная передача, шкив, звёздочка,
           полумуфта — силы считаются по моменту и размерам; остальное — строкой в таблице «Нагрузки».
           Fв — вертикальная плоскость (вниз — минус), Fг — горизонтальная, Fa — осевая;
           T — крутящий момент: подводимый «+», снимаемый «−», сумма должна быть равна 0.
        5. Материал и запасы — σт, σв, пределы выносливости, [S], шероховатость, упрочнение.
        6. «Подобрать диаметры» — проектировочный расчёт: по нагрузкам и раскладке ступеней программа предлагает
           диаметры (ряд ГОСТ 6636, подшипники кратно 5 мм), подшипники и шпонки; применяется после просмотра.
        Посадка с натягом подбирается по ГОСТ 25347 (H7/p6 … H8/u8): наименьший натяг передаёт нагрузку,
        наибольший не превышает допустимого для ступицы и вала.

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

        Слева — дерево вала, как в Ansys: Геометрия (ступени), Материал, Соединения, Опоры, Нагрузки, Настройки анализа,
        Решение (эпюры и проверки). Выбранный пункт — в «Подробностях» под деревом, значения правятся прямо в ячейках
        (Enter — применить, Esc — вернуть). Правая кнопка — «Вставить», Delete — удалить.
        Чертёж: курсор показывает значения в сечении; щелчок выбирает элемент той ветки дерева, что открыта,
        в «Решении» — расчётное сечение. «Файл» → «Последние» — недавние схемы и валы.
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
