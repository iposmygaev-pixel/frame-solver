using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Sopromat.App.Editor;
using Sopromat.App.Tables;
using Sopromat.Core.Catalogs;
using Sopromat.Core.Design;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>Главное окно: клавиатура, файлы, меню, справка.</summary>
public partial class MainWindow
{
    // ================= Клавиатура =================

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        var focused = FocusManager?.GetFocusedElement() as Visual;
        bool inText = focused is TextBox;
        var grid = focused as DataGrid ?? focused?.FindAncestorOfType<DataGrid>();
        bool ctrl = e.KeyModifiers.HasFlag(CommandModifier), shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.N: OnNew(null, e); break;
                case Key.O: OnOpen(null, e); break;
                case Key.S when shift: OnSaveAs(null, e); break;
                case Key.S: OnSave(null, e); break;
                case Key.Z when shift && !inText: _doc.Redo(); break; // ⌘+Shift+Z на macOS
                case Key.Z when !inText: _doc.Undo(); break;
                case Key.Y when !inText: _doc.Redo(); break;
                case Key.F: Scheme.FitAll(); break;
                default: return;
            }
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F1) { OnHelpWorkflow(null, e); e.Handled = true; return; }
        if (inText) return;

        if (e.Key == Key.Escape) { SetTool(Tool.Select); _doc.Select(null); e.Handled = true; return; }
        // На клавиатуре Mac клавиша «delete» — это Backspace.
        if (e.Key == Key.Delete || e.Key == Key.Back)
        {
            if (grid is not null && _deleteRows.TryGetValue(grid, out var del))
            {
                var rows = grid.SelectedItems.Cast<object>().ToList();
                if (rows.Count > 0) del(rows);
            }
            else _doc.DeleteSelected();
            e.Handled = true;
            return;
        }
        if (grid is not null || e.KeyModifiers != KeyModifiers.None) return;

        Tool? tool = e.Key switch
        {
            Key.V => Tool.Select, Key.B => Tool.Bar, Key.N => Tool.Node, Key.S => Tool.Support, Key.H => Tool.Hinge,
            Key.F => Tool.NodalLoad, Key.P => Tool.PointLoad, Key.Q => Tool.DistributedLoad, Key.D => Tool.Delete,
            Key.T => Tool.Temperature, Key.O => Tool.Settlement,
            _ => null,
        };
        ResultView? view = e.Key switch
        {
            Key.D0 or Key.NumPad0 => ResultView.None, Key.D1 or Key.NumPad1 => ResultView.N, Key.D2 or Key.NumPad2 => ResultView.Q,
            Key.D3 or Key.NumPad3 => ResultView.M, Key.D4 or Key.NumPad4 => ResultView.Deformed,
            Key.D5 or Key.NumPad5 => ResultView.Stress,
            Key.D6 or Key.NumPad6 => ResultView.Buckling, _ => null,
        };
        if (tool is { } t) { SetTool(t); e.Handled = true; }
        else if (view is { } v) { SetView(v); e.Handled = true; }
    }

    // ================= Файл и меню =================

    private static readonly FilePickerFileType ProjectType = new("Проект Sopromat") { Patterns = new[] { "*.sopromat.json", "*.json" } };

    private async Task<bool> ConfirmDiscard()
    {
        if (!_doc.IsDirty) return true;
        var answer = await Dialogs.Ask(this, "Несохранённые изменения", "Сохранить изменения в проекте?", "Сохранить", "Не сохранять", "Отмена");
        return answer switch
        {
            0 => await SaveAsync(false),
            1 => true,
            _ => false,
        };
    }

    private async void OnNew(object? sender, RoutedEventArgs e)
    {
        if (!await ConfirmDiscard()) return;
        _doc.New();
        Scheme.FitAll();
    }

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (!await ConfirmDiscard()) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Открыть проект", AllowMultiple = false, FileTypeFilter = new[] { ProjectType },
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) OpenFile(path);
    }

    private async void OnSave(object? sender, RoutedEventArgs e) => await SaveAsync(false);
    private async void OnSaveAs(object? sender, RoutedEventArgs e) => await SaveAsync(true);

    private async Task<bool> SaveAsync(bool askPath)
    {
        string? path = askPath ? null : _doc.FilePath;
        if (path is null)
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить проект", DefaultExtension = "sopromat.json", SuggestedFileName = "Проект.sopromat.json",
                FileTypeChoices = new[] { ProjectType },
            });
            path = file?.TryGetLocalPath();
            if (path is null) return false;
        }
        try
        {
            _doc.Save(path);
            RecentFiles.Add(path);
            ShowMessage($"Сохранено: {path}");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowMessage($"Не удалось сохранить: {ex.Message}", error: true);
            return false;
        }
    }

    /// <summary>Отчёт PDF: исходные данные, схемы с эпюрами, результаты, прочность, устойчивость.</summary>
    private async Task ExportPdf()
    {
        if (_doc.IsCalculating || _doc.IsStabilityCalculating) { ShowMessage("Идёт расчёт — сформируйте отчёт после его завершения.", error: true); return; }
        if (_doc.Result is null) { ShowMessage("Нет результатов: расчёт не выполнен. " + _doc.Error, error: true); return; }
        string name = _doc.FilePath is null ? "Отчёт" : Path.GetFileName(_doc.FilePath).Replace(ProjectFile.Extension, "");
        var (ok, stamp) = await Report.ReportOptions.AskAsync(this, _doc.FilePath is null ? "Расчёт стержневой системы" : name);
        if (!ok) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Отчёт PDF", DefaultExtension = "pdf", SuggestedFileName = name + ".pdf",
            FileTypeChoices = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } },
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            using (var stream = File.Create(path))
                Report.PdfReport.Write(stream, _doc, _doc.FilePath is null ? "Новый проект" : Path.GetFileName(_doc.FilePath), stamp);
            ShowMessage($"Отчёт сохранён: {path}");
        }
        catch (Exception ex)
        {
            // Любая ошибка записи или построения отчёта — сообщение, а не тихий сбой фоновой задачи.
            ShowMessage($"Не удалось сохранить отчёт: {ex.Message}", error: true);
        }
    }

    private async Task ExportCsv()
    {
        if (_doc.IsCalculating) { ShowMessage("Идёт расчёт — повторите экспорт после его завершения.", error: true); return; }
        if (_doc.Result is null) { ShowMessage("Нет результатов: расчёт не выполнен.", error: true); return; }
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт результатов", DefaultExtension = "csv", SuggestedFileName = "Результаты.csv",
            FileTypeChoices = new[] { new FilePickerFileType("CSV (Excel)") { Patterns = new[] { "*.csv" } } },
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            File.WriteAllText(path, ResultsCsv.Build(_doc.Model, _doc.Result), new UTF8Encoding(true));
            ShowMessage($"Результаты записаны: {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowMessage($"Не удалось записать CSV: {ex.Message}", error: true);
        }
    }

    /// <summary>Последний файл: вал — в модуле «Вал», схема — здесь (с вопросом о несохранённых изменениях).</summary>
    private async Task OpenRecent(string path)
    {
        if (!path.EndsWith(ShaftFile.Extension, StringComparison.OrdinalIgnoreCase) && !await ConfirmDiscard()) return;
        OpenFile(path);
    }

    /// <summary>Открыть модуль «Вал» в отдельном окне (с валом или пустым).</summary>
    internal Shafts.ShaftWindow OpenShaftModule(Sopromat.Core.Shafts.Shaft? shaft)
    {
        var w = new Shafts.ShaftWindow(shaft);
        w.Show();
        return w;
    }

    private async void LoadExample(string key)
    {
        if (!await ConfirmDiscard()) return;
        _doc.LoadModel(Examples.All[key]());
    }


    private async void OnHelpWorkflow(object? sender, RoutedEventArgs e) => await Dialogs.Info(this, "Порядок работы", """
        Работа идёт по шагам — слева в панели «Ход работы» и вкладками ленты сверху.
        Каждая вкладка-шаг открывает внизу свои таблицы и нужный вид схемы.
        Значок у шага: ✓ — готово, ! — есть замечание, ✗ — ошибка, ○ — ещё не сделано.
        Над схемой — подсказка, что сделать дальше, с кнопкой перехода к нужному шагу.
        Строка под лентой — параметры инструмента или короткая подсказка по шагу.

        1. Геометрия — «Стержень»: щелчками по сетке задайте точки цепочкой (правая кнопка — закончить).
           Точные координаты — в таблице «Узлы». Шарнир — щелчок у конца стержня.
        2. Сечения — добавьте сечение (сортамент, круг, труба…) и материал из справочника.
           Новое сечение сразу назначается выделенным стержням и становится сечением новых стержней.
           Сменить сечение потом — в «Свойствах» слева или в таблице «Стержни».
           На схеме стержни окрашены по сечениям.
        3. Опоры — выберите тип опоры и щёлкните по узлу. Схема должна быть неизменяемой.
        4. Нагрузки — выберите загружение сверху, затем инструмент нагрузки и щёлкните по узлу или стержню.
           Значения задаются на панели параметров до щелчка и правятся в таблице «Нагрузки загружения».
           Несколько загружений объединяются в сочетания с коэффициентами.
           «Температура» — нагрев стержня ΔT и перепад по высоте ΔTy; «Смещение опоры» — осадка, сдвиг, поворот.
        5. Результаты — расчёт выполняется автоматически. Эпюры N, Q, M, деформации, реакции;
           огибающая — по всем загружениям и сочетаниям. Числа — в таблицах внизу.
        6. Проверка — прочность σ = |N|/A + |M|/W ≤ [σ] = σт/n и устойчивость (λкр, сжатые стержни).
           «Подобрать» — наименьший профиль, проходящий проверку.

        Отчёт PDF и таблица CSV — вкладка «Файл». Отчёт можно оформить по ЕСКД: рамка, основная надпись
        (ГОСТ 2.104, форма 2 и 2а), «Лист» и «Листов»; значения граф запоминаются.
        Валы машин — отдельный модуль: «Файл» → «Расчёт вала» (ступени, галтели, шпонки, шлицы,
        посадки; изгиб в двух плоскостях, кручение, выносливость с учётом концентрации напряжений).
        """);

    private async void OnHelpSigns(object? sender, RoutedEventArgs e) => await Dialogs.Info(this, "Правила знаков и единицы", """
        Глобальные оси: X вправо, Y вверх; момент и поворот положительны против часовой стрелки.
        Местные оси стержня: x — от начального узла к конечному, y — повёрнута на 90° против часовой.

        N > 0 — растяжение.
        Q > 0 — вращает отсечённую часть по часовой стрелке.
        M > 0 — растянуто волокно со стороны −y местных осей (у горизонтального стержня слева направо — нижнее).
        Эпюра M строится на растянутом волокне; N и Q откладываются положительными в сторону +y.

        Единицы — по системе проекта (вкладка «Вид» → «Единицы»):
          машиностроение — мм, Н, Н·м, Н/мм; сечения — мм², мм⁴, мм³;
          строительство — м, кН, кН·м, кН/м; сечения — см², см⁴, см³.
        Всегда: E, σ — МПа; перемещения — мм; углы — мрад.
        """);

    private async void OnHelpKeys(object? sender, RoutedEventArgs e) => await Dialogs.Info(this, "Клавиши", """
        V — выбор        B — стержень       N — узел         S — опора        H — шарнир
        F — сила в узле  P — сила на стержне  Q — распределённая нагрузка    D — удаление
        T — температура  O — смещение опоры
        0 — схема   1 — N   2 — Q   3 — M   4 — деформированная схема   5 — σ/[σ]   6 — потеря устойчивости
        F1 — порядок работы      Esc — отмена / выбор      Del — удалить выделенное (или строки таблицы)
        Ctrl+Z / Ctrl+Y — отменить / повторить     Ctrl+F — показать всё
        Ctrl+N / Ctrl+O / Ctrl+S / Ctrl+Shift+S — новый / открыть / сохранить / сохранить как
        На macOS вместо Ctrl — ⌘ (Cmd), вместо Del — delete (Backspace).
        Колесо мыши — масштаб; средняя или правая кнопка — сдвиг; правый щелчок — закончить цепочку стержней.
        """);

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_forceClose || !_doc.IsDirty) return;
        e.Cancel = true;
        if (await ConfirmDiscard()) { _forceClose = true; Close(); }
    }
}
