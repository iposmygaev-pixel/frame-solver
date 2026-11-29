using System.ComponentModel;
using Sopromat.App.Editor;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Tables;

/// <summary>
/// Строка редактируемой таблицы. Хранит только ссылку на объект (номер/индекс) и всегда читает
/// актуальную модель документа; запись идёт через <see cref="EditorDocument.Edit"/> (undo + пересчёт).
/// Числа — строками: принимаются и точка, и запятая, неверный ввод просто откатывается.
/// </summary>
public abstract class RowBase : INotifyPropertyChanged
{
    protected RowBase(EditorDocument doc) => Doc = doc;
    protected EditorDocument Doc { get; }
    protected StructuralModel M => Doc.Model;

    // Множители единиц текущей системы (СИ в одной единице отображения).
    protected static double SiLen => Units.L.Si;
    protected static double SiForce => Units.F.Si;
    protected static double SiMoment => Units.Mo.Si;
    protected static double SiLine => Units.Q.Si;
    protected static double SiArea => Units.Ar.Si;
    protected static double SiInertia => Units.In.Si;
    protected static double SiW => Units.Wm.Si;
    protected static double SiSpring => Units.Ks.Si;
    protected static double SiRotSpring => Units.Kr.Si;
    /// <summary>Индекс модели: чтение ячеек за O(1) вместо перебора списков.</summary>
    protected ModelIndex Ix => Doc.Index;

    public abstract string Key { get; }

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    protected void SetNumber(string? text, double scale, Action<StructuralModel, double> apply)
    {
        if (TryParse(text, out double v)) Doc.Edit(m => apply(m, v * scale));
        else Refresh();
    }

    protected static string F(double v, double scale = 1) => (v / scale).ToString("0.######", Culture);

    /// <summary>Разбирает «12: Название» → 12.</summary>
    protected static int? IdOf(string? item) =>
        item is not null && int.TryParse(item.Split(':')[0].Trim(), out int id) ? id : null;
}

/// <summary>
/// Строка объекта модели: <see cref="Locate"/> находит объект в модели (при записи — в изменяемой копии).
/// Чтение ячеек — через индекс документа (<see cref="Current"/>).
/// </summary>
public abstract class EntityRow<T> : RowBase where T : class
{
    protected EntityRow(EditorDocument doc) : base(doc) { }

    /// <summary>Объект в данной модели.</summary>
    protected abstract T Locate(StructuralModel m);
    /// <summary>Объект в текущей модели (для чтения).</summary>
    protected abstract T Current { get; }

    protected void Do(Action<T> change) => Doc.Edit(m => change(Locate(m)));

    /// <summary>Число в единицах отображения → СИ; неверный ввод откатывается.</summary>
    protected void Num(string? text, double scale, Action<T, double> apply)
    {
        if (TryParse(text, out double v)) Do(x => apply(x, v * scale));
        else Refresh();
    }

    /// <summary>Необязательное число: пустая ячейка — 0 («не задано»).</summary>
    protected void Optional(string? text, double scale, Action<T, double> apply)
    {
        if (string.IsNullOrWhiteSpace(text)) Do(x => apply(x, 0));
        else Num(text, scale, apply);
    }

    /// <summary>Номер существующего объекта (узла, стержня); иначе ввод откатывается.</summary>
    protected void Ref(string? text, Func<int, bool> exists, Action<T, int> apply)
    {
        if (int.TryParse(text?.Trim(), out int id) && exists(id)) Do(x => apply(x, id));
        else Refresh();
    }
}

public sealed class NodeRow : EntityRow<Node>
{
    private readonly int _id;
    public NodeRow(EditorDocument doc, int id) : base(doc) => _id = id;
    protected override Node Locate(StructuralModel m) => m.Nodes.First(n => n.Id == _id);
    protected override Node Current => Ix.Nodes[_id];
    public override string Key => _id.ToString();

    public int Id => _id;
    public string X { get => F(Current.X, SiLen); set => Num(value, SiLen, (n, v) => n.X = v); }
    public string Y { get => F(Current.Y, SiLen); set => Num(value, SiLen, (n, v) => n.Y = v); }
    public string Support => Ix.SupportsByNode.GetValueOrDefault(_id) is { } s ? SupportNames.KindName(s) : "";
}

public sealed class BarRow : EntityRow<Bar>
{
    private readonly int _id;
    public BarRow(EditorDocument doc, int id) : base(doc) => _id = id;
    protected override Bar Locate(StructuralModel m) => m.Bars.First(b => b.Id == _id);
    protected override Bar Current => Ix.Bars[_id];
    private Bar B => Current;
    public override string Key => _id.ToString();

    public int Id => _id;
    /// <summary>Только существующий узел, отличный от другого конца стержня.</summary>
    public string Start { get => B.StartNodeId.ToString(); set => Ref(value, id => Ix.Nodes.ContainsKey(id) && id != B.EndNodeId, (b, id) => b.StartNodeId = id); }
    public string End { get => B.EndNodeId.ToString(); set => Ref(value, id => Ix.Nodes.ContainsKey(id) && id != B.StartNodeId, (b, id) => b.EndNodeId = id); }
    public string Length => Ix.TryGeometry(B, out _) ? F(Ix.Length(B), SiLen) : "—";
    public string Section
    {
        get => Ix.Sections.GetValueOrDefault(B.SectionId) is { } s ? $"{s.Id}: {s.Name}" : $"{B.SectionId}: ?";
        set { if (IdOf(value) is { } id && Ix.Sections.ContainsKey(id)) Do(b => b.SectionId = id); }
    }
    public string Material
    {
        get => Ix.Materials.GetValueOrDefault(B.MaterialId) is { } s ? $"{s.Id}: {s.Name}" : $"{B.MaterialId}: ?";
        set { if (IdOf(value) is { } id && Ix.Materials.ContainsKey(id)) Do(b => b.MaterialId = id); }
    }
    public string Mu { get => F(B.BucklingFactor); set => Num(value, 1, (b, v) => b.BucklingFactor = v); }
    public bool StartHinge { get => B.StartHinge; set => Do(b => b.StartHinge = value); }
    public bool EndHinge { get => B.EndHinge; set => Do(b => b.EndHinge = value); }
}

/// <summary>Названия типов опор (по набору связей).</summary>
public static class SupportNames
{
    public static readonly string[] Kinds = { "Шарнирно-неподвижная", "Шарнирно-подвижная", "Заделка", "Скользящая заделка" };

    public static string KindName(Support s) => (s.FixX, s.FixY, s.FixRz) switch
    {
        (true, true, false) => Kinds[0],
        (false, true, false) => Kinds[1],
        (true, true, true) => Kinds[2],
        (false, true, true) => Kinds[3],
        _ => "Особая",
    };
}

/// <summary>Короткие подписи направлений распределённой нагрузки (строка параметров инструмента).</summary>
public static class LoadDirections
{
    public static readonly string[] Short = { "Y глоб.", "X глоб.", "y мест.", "x мест." };
    public static readonly LoadDirection[] Values = { LoadDirection.GlobalY, LoadDirection.GlobalX, LoadDirection.LocalY, LoadDirection.LocalX };
}

/// <summary>Формула сочетания загружений.</summary>
public static class CombinationFormula
{
    /// <summary>
    /// Формула сочетания: «k*номер» через «+» или «−», например «1.1*1 + 1.2*2 − 0.5*3»; «2» — то же, что «1*2».
    /// Знаки умножения: *, ×, ·. Повторы одного загружения складываются. null — формула неверна.
    /// </summary>
    public static List<CombinationTerm>? Parse(string? text)
    {
        var src = (text ?? "").Replace('−', '-').Replace('–', '-').Replace('×', '*').Replace('·', '*').Replace(" ", "");
        if (src.Length == 0) return null;
        // Разбить на слагаемые по знакам «+»/«−», не трогая показатель степени (1e-3).
        var parts = new List<string>();
        int start = 0;
        for (int i = 1; i < src.Length; i++)
            if (src[i] is '+' or '-' && src[i - 1] is not ('e' or 'E' or '*' or '+' or '-'))
            {
                parts.Add(src[start..i]);
                start = i;
            }
        parts.Add(src[start..]);

        var result = new List<CombinationTerm>();
        foreach (var raw in parts)
        {
            string part = raw.StartsWith('+') ? raw[1..] : raw;
            double sign = 1;
            if (part.StartsWith('-')) { sign = -1; part = part[1..]; }
            var p = part.Split('*');
            double k; int id;
            if (p.Length == 1 && int.TryParse(p[0], out id)) k = 1;
            else if (p.Length == 2 && TryParse(p[0], out k) && int.TryParse(p[1], out id)) { }
            else return null;
            if (id <= 0) return null;
            if (result.FirstOrDefault(t => t.LoadCaseId == id) is { } same) same.Factor += sign * k;
            else result.Add(new CombinationTerm(id, sign * k));
        }
        return result.Count > 0 ? result : null;
    }

    /// <summary>Формула для показа: «1.1*1 + 1.2*2 − 0.9*3».</summary>
    public static string Format(LoadCombination c) => string.Join("", c.Terms.Select((t, i) =>
        (i == 0 ? (t.Factor < 0 ? "−" : "") : t.Factor < 0 ? " − " : " + ") + $"{Math.Abs(t.Factor).ToString("0.###", Culture)}*{t.LoadCaseId}"));
}

/// <summary>Строка проверки устойчивости стержня; μ редактируется прямо в таблице.</summary>
public sealed class BucklingRow : RowBase
{
    private readonly int _id;
    public BucklingRow(EditorDocument doc, int id) : base(doc) => _id = id;
    public override string Key => _id.ToString();
    private Sopromat.Core.Design.BarBuckling? Bk => Doc.BucklingOf(_id);
    private bool Compressed => Bk is { Status: not Sopromat.Core.Design.BucklingStatus.NotCompressed };

    public int Bar => _id;
    public string Mu
    {
        get => Ix.Bars.TryGetValue(_id, out var b) ? F(b.BucklingFactor) : "";
        set => SetNumber(value, 1, (m, v) => m.Bars.First(b => b.Id == _id).BucklingFactor = v);
    }
    public string Length => Ix.Bars.TryGetValue(_id, out var b) ? F(Ix.Length(b), SiLen) : "";
    public string Status => Bk?.Status switch
    {
        Sopromat.Core.Design.BucklingStatus.Ok => "OK",
        Sopromat.Core.Design.BucklingStatus.Insufficient => "НЕДОСТАТОЧНО",
        Sopromat.Core.Design.BucklingStatus.NotCompressed => "не сжат",
        _ => "—",
    };
    public Avalonia.Media.IBrush StatusBrush => Bk?.Status switch
    {
        Sopromat.Core.Design.BucklingStatus.Ok => Palette.Ok,
        Sopromat.Core.Design.BucklingStatus.Insufficient => Palette.Error,
        _ => Palette.TextDim,
    };
    public string N => Compressed ? (Bk!.N / SiForce).ToString("F2", Culture) : "—";
    public string Lambda => Bk is { } b ? b.Slenderness.ToString("F1", Culture) : "—";
    public string Range => Bk?.Range switch
    {
        Sopromat.Core.Design.BucklingRange.Euler => "Эйлер",
        Sopromat.Core.Design.BucklingRange.Intermediate => "средняя",
        Sopromat.Core.Design.BucklingRange.Short => "малая (σт)",
        _ => "—",
    };
    public string SigmaCr => Bk is { } b ? (b.CriticalStress / MPa).ToString("F1", Culture) : "—";
    public string Ncr => Bk is { } b ? (b.CriticalForce / SiForce).ToString("F1", Culture) : "—";
    public string Safety => Compressed ? Bk!.Safety.ToString("F2", Culture) : "—";
    public string MuFrame => Bk?.MuFromFrame is { } mu ? mu.ToString("F2", Culture) : "—";
    public string Case => Compressed ? Bk!.CaseName : "";
}

// ---------- Результаты (только чтение) ----------

public sealed record ReactionRow(int Node, string Rx, string Ry, string Mz);
public sealed record DisplacementRow(int Node, string Ux, string Uy, string Rz);
public sealed record StrengthRow(int Bar, string Section, string Material, string Sigma, string Allowable, string K,
    string Safety, string X, string Case, string Status, Sopromat.Core.Design.StrengthStatus State);
public sealed record ForceRow(int Bar, string L, string N1, string N2, string Q1, string Q2, string M1, string M2,
    string MMax, string XMax, string MMin, string XMin, string WMax);
