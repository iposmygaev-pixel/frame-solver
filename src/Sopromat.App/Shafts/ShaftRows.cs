using System.Collections.ObjectModel;
using System.ComponentModel;
using Sopromat.Core.Shafts;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Shafts;

/// <summary>
/// Строка таблицы вала: номер элемента в списке; чтение — из текущего вала, запись — через
/// <see cref="ShaftDocument.Edit"/>. Размеры — в мм, силы — в Н, моменты — в Н·м.
/// </summary>
public abstract class ShaftRow : INotifyPropertyChanged
{
    protected ShaftRow(ShaftDocument doc, int index) { Doc = doc; Index = index; }
    protected ShaftDocument Doc { get; }
    public int Index { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    protected static string Mm(double v) => (v * 1e3).ToString("0.###", Culture);
    protected static string N(double v) => v.ToString("0.###", Culture);

    /// <summary>Число в единицах таблицы → СИ (scale); неверный ввод откатывается.</summary>
    protected void Num(string? text, double scale, Action<Shaft, double> apply, bool allowNegative = true)
    {
        if (TryParse(text, out double v) && (allowNegative || v >= 0)) Doc.Edit(s => apply(s, v * scale));
        else Refresh();
    }

    /// <summary>Пополнить коллекцию строк до нужного числа и перечитать значения (выделение сохраняется).</summary>
    public static void Sync<T>(ObservableCollection<T> rows, int count, Func<int, T> make) where T : ShaftRow
    {
        while (rows.Count > count) rows.RemoveAt(rows.Count - 1);
        foreach (var r in rows) r.Refresh();
        while (rows.Count < count) rows.Add(make(rows.Count));
    }
}

public sealed class StepRow : ShaftRow
{
    public StepRow(ShaftDocument d, int i) : base(d, i) { }
    private ShaftStep S => Doc.Shaft.Steps[Index];
    private void Set(string? t, Action<ShaftStep, double> a, bool neg = false) => Num(t, 1e-3, (s, v) => a(s.Steps[Index], v), neg);

    public int No => Index + 1;
    public string Start => Mm(Doc.Shaft.StepStart(Index));
    public string Length { get => Mm(S.Length); set => Set(value, (s, v) => s.Length = v); }
    public string Diameter { get => Mm(S.Diameter); set => Set(value, (s, v) => s.Diameter = v); }
    public string Bore { get => S.Bore > 0 ? Mm(S.Bore) : ""; set => Set(string.IsNullOrWhiteSpace(value) ? "0" : value, (s, v) => s.Bore = v); }
    public string Fillet
    {
        get => Index + 1 < Doc.Shaft.Steps.Count ? Mm(S.FilletRight) : "—";
        set { if (Index + 1 < Doc.Shaft.Steps.Count) Set(value, (s, v) => s.FilletRight = v); }
    }
    public string ChamferLeft { get => Mm(S.ChamferLeft); set => Set(value, (s, v) => s.ChamferLeft = v); }
    public string ChamferRight { get => Mm(S.ChamferRight); set => Set(value, (s, v) => s.ChamferRight = v); }
}

public sealed class JointRow : ShaftRow
{
    public JointRow(ShaftDocument d, int i) : base(d, i) { }
    private ShaftJoint J => Doc.Shaft.Joints[Index];
    private void Set(string? t, Action<ShaftJoint, double> a) => Num(t, 1e-3, (s, v) => a(s.Joints[Index], v), false);

    public static readonly string[] Kinds = { "Шпоночный паз", "Шлицы прямобочные", "Шлицы эвольвентные", "Посадка с натягом", "Канавка под кольцо" };
    public static readonly string[] Cutters = { "концевая фреза", "дисковая фреза" };

    public int No => Index + 1;
    public string Kind
    {
        get => Kinds[(int)J.Kind];
        set { int k = Array.IndexOf(Kinds, value); if (k >= 0) Doc.Edit(s => s.Joints[Index].Kind = (JointKind)k); }
    }
    public string Start { get => Mm(J.Start); set => Set(value, (j, v) => j.Start = v); }
    public string Length { get => Mm(J.Length); set => Set(value, (j, v) => j.Length = v); }
    public string Width { get => J.Kind is JointKind.Keyway or JointKind.RingGroove ? Mm(J.Width) : "—"; set => Set(value, (j, v) => j.Width = v); }
    public string Depth { get => J.Kind == JointKind.PressFit ? "—" : Mm(J.Depth); set => Set(value, (j, v) => j.Depth = v); }
    public string Cutter
    {
        get => J.Kind == JointKind.Keyway ? Cutters[(int)J.Cutter] : "—";
        set { int k = Array.IndexOf(Cutters, value); if (k >= 0) Doc.Edit(s => s.Joints[Index].Cutter = (KeywayCutter)k); }
    }
    public string Note { get => J.Note; set => Doc.Edit(s => s.Joints[Index].Note = value ?? ""); }
}

public sealed class BearingRow : ShaftRow
{
    public BearingRow(ShaftDocument d, int i) : base(d, i) { }
    private ShaftBearing B => Doc.Shaft.Bearings[Index];
    public string Name => ((char)('A' + Index)).ToString();
    public string X { get => Mm(B.X); set => Num(value, 1e-3, (s, v) => s.Bearings[Index].X = v, false); }
    /// <summary>Осевая опора одна: отметка здесь снимает её с остальных.</summary>
    public bool Axial
    {
        get => B.Axial;
        set => Doc.Edit(s => { for (int i = 0; i < s.Bearings.Count; i++) s.Bearings[i].Axial = value && i == Index; });
    }
    public string Note { get => B.Note; set => Doc.Edit(s => s.Bearings[Index].Note = value ?? ""); }
}

public sealed class LoadRow : ShaftRow
{
    public LoadRow(ShaftDocument d, int i) : base(d, i) { }
    private ShaftLoad L => Doc.Shaft.Loads[Index];
    private void Set(string? t, double scale, Action<ShaftLoad, double> a) => Num(t, scale, (s, v) => a(s.Loads[Index], v));

    public int No => Index + 1;
    public string X { get => Mm(L.X); set => Set(value, 1e-3, (l, v) => l.X = v); }
    public string Fv { get => N(L.Fv); set => Set(value, 1, (l, v) => l.Fv = v); }
    public string Fh { get => N(L.Fh); set => Set(value, 1, (l, v) => l.Fh = v); }
    public string Fa { get => N(L.Fa); set => Set(value, 1, (l, v) => l.Fa = v); }
    public string Mv { get => N(L.Mv); set => Set(value, 1, (l, v) => l.Mv = v); }
    public string Mh { get => N(L.Mh); set => Set(value, 1, (l, v) => l.Mh = v); }
    public string T { get => N(L.T); set => Set(value, 1, (l, v) => l.T = v); }
    public string Note { get => L.Note; set => Doc.Edit(s => s.Loads[Index].Note = value ?? ""); }
}

/// <summary>Строка проверки сечения (только чтение).</summary>
public sealed record SectionCheckRow(double XValue, string X, string Name, string D, string M, string T, string SigmaEq, string StaticSafety,
    string KSigma, string KTau, string KSigmaD, string KTauD, string SSigma, string STau, string S, string Status, bool Bad);

public sealed record ReactionRow(string Name, string X, string Rv, string Rh, string R, string Ra, string Slope);
