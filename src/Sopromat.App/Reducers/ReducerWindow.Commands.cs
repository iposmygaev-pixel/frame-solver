using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Sopromat.App.Outline;
using Sopromat.App.Shafts;
using Sopromat.Core.Machine;
using Sopromat.Core.Reducers;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;
using static Sopromat.App.RibbonKit;

namespace Sopromat.App.Reducers;

/// <summary>Команды модуля «Редуктор»: ступени, валы, файлы, записка, эскизы.</summary>
public sealed partial class ReducerWindow
{
    // ================= Команды =================

    internal ShaftWindow OpenShaftForTest(int i) => OpenShaft(i);
    internal void AddStageForTest() => AddStage();

    private void AddStage()
    {
        if (_doc.Reducer.Stages.Count >= 3) { ShowMessage("Не больше трёх ступеней.", error: true); return; }
        _doc.Edit(r =>
        {
            var last = r.Stages[^1];
            r.Stages.Add(last with { Kind = StageKind.Cylindrical, U = 3.15, Module = 0, Z1 = 0, Z2 = 0, Width = 0, X1 = 0, X2 = 0, Placement = GearPlacement.Symmetric });
            ReducerAnalysis.CreateShafts(r);
        });
        ShowMessage("Ступень добавлена, валы пересозданы.");
    }

    private void RemoveStage()
    {
        if (_doc.Reducer.Stages.Count <= 1) { ShowMessage("Должна остаться хотя бы одна ступень.", error: true); return; }
        _doc.Edit(r => { r.Stages.RemoveAt(r.Stages.Count - 1); ReducerAnalysis.CreateShafts(r); });
    }

    private void RecreateShafts() => _doc.Edit(ReducerAnalysis.CreateShafts);

    /// <summary>Подобрать диаметры вала по нагрузкам от передач (ряд ГОСТ 6636, подшипники, шпонки).</summary>
    internal void DesignShaft(int i)
    {
        if (_doc.Result?.LoadedShafts.ElementAtOrDefault(i) is not { } loaded) { ShowMessage("Сначала нужен выполненный расчёт.", error: true); return; }
        try
        {
            var p = ShaftDesigner.Propose(loaded, 25e6);
            _doc.Edit(r => ShaftDesigner.Apply(r.Shafts[i], p));
            ShowMessage($"Вал {i + 1}: диаметры, подшипники и шпонки подобраны по нагрузкам.");
        }
        catch (Core.Analysis.ModelValidationException ex) { ShowMessage(string.Join(" ", ex.Errors), error: true); }
    }

    private void DesignAll() { for (int i = 0; i < _doc.Reducer.Shafts.Count; i++) DesignShaft(i); }

    /// <summary>Вал — в модуле «Вал» (с нагрузками от передач); его изменения возвращаются в редуктор.</summary>
    internal ShaftWindow OpenShaft(int i)
    {
        var shaft = _doc.Result?.LoadedShafts.ElementAtOrDefault(i)?.Clone() ?? _doc.Reducer.Shafts[i].Clone();
        var w = new ShaftWindow(shaft) { Title = $"Вал {i + 1} редуктора" };
        w.Document.Changed += () =>
        {
            var copy = w.Document.Shaft.Clone();
            copy.Loads.RemoveAll(l => l.Note.StartsWith(ReducerAnalysis.AutoTag));
            _doc.Edit(r => r.Shafts[i] = copy);
        };
        w.Show();
        return w;
    }

    // ================= Файлы и записка =================

    private static readonly FilePickerFileType ReducerType = new("Редуктор Sopromat") { Patterns = new[] { "*" + ReducerFile.Extension } };

    private async Task<bool> ConfirmDiscard()
    {
        if (!_doc.IsDirty) return true;
        int k = await Dialogs.Ask(this, "Редуктор изменён", "Сохранить изменения?", "Сохранить", "Не сохранять", "Отмена");
        return k switch { 0 => await Save(false), 1 => true, _ => false };
    }

    private async Task New(int stages)
    {
        if (await ConfirmDiscard()) _doc.Replace(ReducerAnalysis.Example(stages), null);
    }

    private async Task NewKind(StageKind kind)
    {
        if (await ConfirmDiscard()) _doc.Replace(ReducerAnalysis.Example(kind), null);
    }

    private async Task OpenFile()
    {
        if (!await ConfirmDiscard()) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Открыть редуктор", FileTypeFilter = new[] { ReducerType } });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        try { _doc.Replace(ReducerFile.Load(path), path); RecentFiles.Add(path); }
        catch (Exception ex) when (ex is ProjectFormatException or IOException or UnauthorizedAccessException) { ShowMessage("Не удалось открыть: " + ex.Message, error: true); }
    }

    private async Task<bool> Save(bool ask)
    {
        string? path = _doc.FilePath;
        if (ask || path is null)
        {
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить редуктор", DefaultExtension = "reducer.json", SuggestedFileName = AtomicFile.SafeName(_doc.Reducer.Name) + ReducerFile.Extension,
                FileTypeChoices = new[] { ReducerType },
            });
            path = f?.TryGetLocalPath();
            if (path is null) return false;
        }
        try { _doc.Save(path); RecentFiles.Add(path); ShowMessage("Сохранено: " + path); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowMessage("Не удалось сохранить: " + ex.Message, error: true); return false; }
    }

    private async Task ExportDxf(int i)
    {
        var shaft = _doc.Reducer.Shafts[i];
        var result = _doc.Result?.Shafts.ElementAtOrDefault(i);
        await FileExport.Export(this, "Эскиз вала DXF", FileExport.Dxf, $"{_doc.Reducer.Name} — {shaft.Name}", s => ShaftDxf.Write(s, shaft, result),
            (m, e) => ShowMessage(m, e), "Эскиз сохранён");
    }

    private async Task ExportNote()
    {
        if (_doc.Result is null) { ShowMessage("Записка невозможна: расчёт не выполнен. " + _doc.Error, error: true); return; }
        var (ok, stamp) = await Report.ReportOptions.AskAsync(this, $"{_doc.Reducer.Name}. Пояснительная записка");
        if (!ok) return;
        await FileExport.Export(this, "Пояснительная записка", FileExport.Pdf, _doc.Reducer.Name + " — ПЗ", s => ReducerNote.Write(s, _doc, stamp),
            (m, e) => ShowMessage(m, e), "Записка сохранена");
    }
}
