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
    /// <summary>Высота шпонки (пусто — по ГОСТ 23360).</summary>
    public string KeyHeight
    {
        get => J.Kind != JointKind.Keyway ? "—" : J.KeyHeight > 0 ? Mm(J.KeyHeight) : $"({ShaftStandards.Key(DiameterMm).h:0.#})";
        set => Num(string.IsNullOrWhiteSpace(value) || value.StartsWith('(') ? "0" : value, 1e-3, (s, v) => s.Joints[Index].KeyHeight = v, false);
    }
    /// <summary>Число зубьев шлицев (пусто — по ГОСТ).</summary>
    public string Teeth
    {
        get => J.Kind is JointKind.StraightSpline or JointKind.InvoluteSpline
            ? J.Teeth > 0 ? J.Teeth.ToString() : $"({ShaftStandards.SplineTeeth(J.Kind, DiameterMm)})" : "—";
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith('(')) Doc.Edit(s => s.Joints[Index].Teeth = 0);
            else if (int.TryParse(value, out int z) && z >= 3) Doc.Edit(s => s.Joints[Index].Teeth = z);
            else Refresh();
        }
    }
    /// <summary>Наружный диаметр ступицы посадки (пусто — 1.6·d).</summary>
    public string HubDiameter
    {
        get => J.Kind != JointKind.PressFit ? "—" : J.HubDiameter > 0 ? Mm(J.HubDiameter) : $"({1.6 * DiameterMm:0.#})";
        set => Num(string.IsNullOrWhiteSpace(value) || value.StartsWith('(') ? "0" : value, 1e-3, (s, v) => s.Joints[Index].HubDiameter = v, false);
    }
    private double DiameterMm
    {
        get
        {
            var s = Doc.Shaft;
            return s.Length > 0 ? s.DiameterAt(Math.Clamp(J.Start + J.Length / 2, 0, s.Length - 1e-12)) * 1e3 : 0;
        }
    }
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

    public static readonly string[] Kinds = Enum.GetValues<BearingKind>().Select(ShaftStandards.KindName).ToArray();
    public string Kind
    {
        get => Kinds[(int)B.Kind];
        set { int k = Array.IndexOf(Kinds, value); if (k >= 0) Doc.Edit(s => s.Bearings[Index].Kind = (BearingKind)k); }
    }

    /// <summary>Каталог для выпадающего списка: «209  (d45×D85×B19, C = 33.2 кН)».</summary>
    public static IEnumerable<string> Catalog() =>
        ShaftStandards.Bearings.OrderBy(b => b.D).ThenBy(b => b.Designation)
            .Select(b => $"{b.Designation}  (d{b.D:0}×D{b.OuterD:0}×B{b.B:0}, C = {b.C / 1e3:0.#} кН, {ShaftStandards.KindName(b.Kind)})");

    /// <summary>Обозначение: выбор из каталога заполняет тип, C и C0; иначе — просто подпись.</summary>
    public string Designation
    {
        get => B.Designation;
        set
        {
            string code = (value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            var size = ShaftStandards.Bearings.FirstOrDefault(b => b.Designation == code);
            Doc.Edit(s =>
            {
                var b = s.Bearings[Index];
                b.Designation = code;
                if (size is not null) { b.Kind = size.Kind; b.C = size.C; b.C0 = size.C0; b.E = size.E; b.Y = size.Y; }
            });
        }
    }
    public string C { get => B.C > 0 ? N(B.C / 1e3) : ""; set => Num(string.IsNullOrWhiteSpace(value) ? "0" : value, 1e3, (s, v) => s.Bearings[Index].C = v, false); }
    public string C0 { get => B.C0 > 0 ? N(B.C0 / 1e3) : ""; set => Num(string.IsNullOrWhiteSpace(value) ? "0" : value, 1e3, (s, v) => s.Bearings[Index].C0 = v, false); }
    /// <summary>Конический: e и Y по каталогу (пусто — 0.37 и 1.6).</summary>
    public string E
    {
        get => B.Kind != BearingKind.TaperedRoller ? "—" : B.E > 0 ? N(B.E) : "(0.37)";
        set => Num(string.IsNullOrWhiteSpace(value) || value.StartsWith('(') ? "0" : value, 1, (s, v) => s.Bearings[Index].E = v, false);
    }
    public string Y
    {
        get => B.Kind != BearingKind.TaperedRoller ? "—" : B.Y > 0 ? N(B.Y) : "(1.6)";
        set => Num(string.IsNullOrWhiteSpace(value) || value.StartsWith('(') ? "0" : value, 1, (s, v) => s.Bearings[Index].Y = v, false);
    }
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
    public string Mass { get => L.Mass > 0 ? N(L.Mass) : ""; set => Num(string.IsNullOrWhiteSpace(value) ? "0" : value, 1, (s, v) => s.Loads[Index].Mass = v, false); }
    public string Module { get => L.Module > 0 ? Mm(L.Module) : ""; set => Num(string.IsNullOrWhiteSpace(value) ? "0" : value, 1e-3, (s, v) => s.Loads[Index].Module = v, false); }
    public string Note { get => L.Note; set => Doc.Edit(s => s.Loads[Index].Note = value ?? ""); }
}

/// <summary>Строка проверки сечения (только чтение).</summary>
public sealed record SectionCheckRow(double XValue, string X, string Name, string D, string M, string T, string SigmaEq, string StaticSafety,
    string KSigma, string KTau, string KSigmaD, string KTauD, string SSigma, string STau, string S, string Status, bool Bad);

public sealed record BearingCheckRow(string Name, string X, string Rv, string Rh, string Fr, string S, string Fa, string XY, string P,
    string C, string Lh, string RequiredLh, string Slope, string AllowSlope, string Status, string Note, bool Bad);

public sealed record JointCheckRow(string Name, string T, string Length, string Crush, string AllowCrush, string Shear, string AllowShear,
    string Pressure, string Interference, string Fit, string Status, string Detail, bool Bad);

public sealed record StiffnessRow(string Name, string Value, string Allowable, string Status, bool Bad);
