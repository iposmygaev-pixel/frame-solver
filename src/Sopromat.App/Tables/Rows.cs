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
    public string Support => Ix.SupportsByNode.GetValueOrDefault(_id) is { } s ? SupportRow.KindName(s) : "";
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

public sealed class SupportRow : EntityRow<Support>
{
    private readonly int _node;
    public SupportRow(EditorDocument doc, int node) : base(doc) => _node = node;
    protected override Support Locate(StructuralModel m) => m.Supports.First(s => s.NodeId == _node);
    protected override Support Current => Ix.SupportsByNode[_node];
    private Support S => Current;
    public override string Key => _node.ToString();

    public static readonly string[] Kinds = { "Шарнирно-неподвижная", "Шарнирно-подвижная", "Заделка", "Скользящая заделка" };

    public static string KindName(Support s) => (s.FixX, s.FixY, s.FixRz) switch
    {
        (true, true, false) => Kinds[0],
        (false, true, false) => Kinds[1],
        (true, true, true) => Kinds[2],
        (false, true, true) => Kinds[3],
        _ => "Особая",
    };

    public int Node => _node;
    public string Kind
    {
        get => KindName(S);
        set
        {
            int k = Array.IndexOf(Kinds, value);
            if (k < 0) return;
            Do(s => { s.FixX = k is 0 or 2; s.FixY = true; s.FixRz = k >= 2; });
        }
    }
    public bool FixX { get => S.FixX; set => Do(s => s.FixX = value); }
    public bool FixY { get => S.FixY; set => Do(s => s.FixY = value); }
    public bool FixRz { get => S.FixRz; set => Do(s => s.FixRz = value); }
    public string Angle { get => F(S.Angle); set => Num(value, 1, (s, v) => s.Angle = v); }
    public string SpringX { get => F(S.SpringX, SiSpring); set => Num(value, SiSpring, (s, v) => s.SpringX = v); }
    public string SpringY { get => F(S.SpringY, SiSpring); set => Num(value, SiSpring, (s, v) => s.SpringY = v); }
    public string SpringRz { get => F(S.SpringRz, SiRotSpring); set => Num(value, SiRotSpring, (s, v) => s.SpringRz = v); }
}

/// <summary>Строка нагрузки: загружение + индекс в списке нагрузок.</summary>
public abstract class LoadRow<T> : EntityRow<T> where T : Load
{
    protected LoadRow(EditorDocument doc, int caseId, int index) : base(doc) { CaseId = caseId; Index = index; }
    public int CaseId { get; }
    public int Index { get; }
    public override string Key => $"{CaseId}/{Index}";
    protected override T Locate(StructuralModel m) => (T)m.LoadCases.First(c => c.Id == CaseId).Loads[Index];
    protected override T Current => (T)Ix.LoadCases[CaseId].Loads[Index];
    protected T L => Current;
    protected bool NodeExists(int id) => Ix.Nodes.ContainsKey(id);
    protected bool BarExists(int id) => Ix.Bars.ContainsKey(id);
}

public sealed class NodalLoadRow : LoadRow<NodalLoad>
{
    public NodalLoadRow(EditorDocument d, int c, int i) : base(d, c, i) { }
    public string Node { get => L.NodeId.ToString(); set => Ref(value, NodeExists, (l, id) => l.NodeId = id); }
    public string Fx { get => F(L.Fx, SiForce); set => Num(value, SiForce, (l, v) => l.Fx = v); }
    public string Fy { get => F(L.Fy, SiForce); set => Num(value, SiForce, (l, v) => l.Fy = v); }
    public string Mz { get => F(L.Mz, SiMoment); set => Num(value, SiMoment, (l, v) => l.Mz = v); }
}

public sealed class PointLoadRow : LoadRow<BarPointLoad>
{
    public PointLoadRow(EditorDocument d, int c, int i) : base(d, c, i) { }
    public string Bar { get => L.BarId.ToString(); set => Ref(value, BarExists, (l, id) => l.BarId = id); }
    public string Position { get => F(L.Position, SiLen); set => Num(value, SiLen, (l, v) => l.Position = v); }
    public string Fx { get => F(L.Fx, SiForce); set => Num(value, SiForce, (l, v) => l.Fx = v); }
    public string Fy { get => F(L.Fy, SiForce); set => Num(value, SiForce, (l, v) => l.Fy = v); }
    public string Mz { get => F(L.Mz, SiMoment); set => Num(value, SiMoment, (l, v) => l.Mz = v); }
    public bool Local { get => L.Axes == LoadAxes.Local; set => Do(l => l.Axes = value ? LoadAxes.Local : LoadAxes.Global); }
}

public sealed class DistributedLoadRow : LoadRow<BarDistributedLoad>
{
    public DistributedLoadRow(EditorDocument d, int c, int i) : base(d, c, i) { }

    public static readonly string[] Directions = { "Y глоб.", "X глоб.", "y мест.", "x мест." };
    private static readonly LoadDirection[] DirValues = { LoadDirection.GlobalY, LoadDirection.GlobalX, LoadDirection.LocalY, LoadDirection.LocalX };

    public string Bar { get => L.BarId.ToString(); set => Ref(value, BarExists, (l, id) => l.BarId = id); }
    public string Start { get => F(L.Start, SiLen); set => Num(value, SiLen, (l, v) => l.Start = v); }
    /// <summary>Пусто — до конца стержня.</summary>
    public string End
    {
        get => L.End is { } e ? F(e, SiLen) : "";
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Do(l => l.End = null);
            else Num(value, SiLen, (l, v) => l.End = v);
        }
    }
    public string Q1 { get => F(L.Q1, SiLine); set => Num(value, SiLine, (l, v) => l.Q1 = v); }
    public string Q2 { get => F(L.Q2, SiLine); set => Num(value, SiLine, (l, v) => l.Q2 = v); }
    public string Direction
    {
        get => Directions[Array.IndexOf(DirValues, L.Direction)];
        set { int k = Array.IndexOf(Directions, value); if (k >= 0) Do(l => l.Direction = DirValues[k]); }
    }
    public bool Projected { get => L.Projected; set => Do(l => l.Projected = value); }
}

public sealed class TemperatureRow : LoadRow<BarTemperatureLoad>
{
    public TemperatureRow(EditorDocument d, int c, int i) : base(d, c, i) { }
    public string Bar { get => L.BarId.ToString(); set => Ref(value, BarExists, (l, id) => l.BarId = id); }
    public string DeltaT { get => F(L.DeltaT); set => Num(value, 1, (l, v) => l.DeltaT = v); }
    public string Gradient { get => F(L.Gradient); set => Num(value, 1, (l, v) => l.Gradient = v); }
}

public sealed class SettlementRow : LoadRow<SupportDisplacement>
{
    public SettlementRow(EditorDocument d, int c, int i) : base(d, c, i) { }
    public string Node { get => L.NodeId.ToString(); set => Ref(value, id => Ix.SupportsByNode.ContainsKey(id), (l, id) => l.NodeId = id); }
    public string Dx { get => F(L.Dx, mm); set => Num(value, mm, (l, v) => l.Dx = v); }
    public string Dy { get => F(L.Dy, mm); set => Num(value, mm, (l, v) => l.Dy = v); }
    public string Rz { get => F(L.Rz, 1e-3); set => Num(value, 1e-3, (l, v) => l.Rz = v); }
}

public sealed class SectionRow : EntityRow<Section>
{
    private readonly int _id;
    public SectionRow(EditorDocument doc, int id) : base(doc) => _id = id;
    protected override Section Locate(StructuralModel m) => m.Sections.First(s => s.Id == _id);
    protected override Section Current => Ix.Sections[_id];
    private Section S => Current;
    public override string Key => _id.ToString();
    public int Id => _id;
    public string Name { get => S.Name; set => Do(s => s.Name = value ?? ""); }
    public string A { get => F(S.A, SiArea); set => Num(value, SiArea, (s, v) => s.A = v); }
    public string I { get => F(S.I, SiInertia); set => Num(value, SiInertia, (s, v) => s.I = v); }
    public string IMin { get => S.IMin > 0 ? F(S.IMin, SiInertia) : ""; set => Optional(value, SiInertia, (s, v) => s.IMin = v); }
    public string W { get => F(S.W, SiW); set => Num(value, SiW, (s, v) => s.W = v); }
    public int Used => M.Bars.Count(b => b.SectionId == _id);   // только для таблицы сечений (их мало)
}

public sealed class MaterialRow : EntityRow<Material>
{
    private readonly int _id;
    public MaterialRow(EditorDocument doc, int id) : base(doc) => _id = id;
    protected override Material Locate(StructuralModel m) => m.Materials.First(x => x.Id == _id);
    protected override Material Current => Ix.Materials[_id];
    private Material Mt => Current;
    public override string Key => _id.ToString();
    public int Id => _id;
    public string Name { get => Mt.Name; set => Do(x => x.Name = value ?? ""); }
    public string E { get => F(Mt.E, MPa); set => Num(value, MPa, (x, v) => x.E = v); }
    public string Yield { get => F(Mt.YieldStrength, MPa); set => Num(value, MPa, (x, v) => x.YieldStrength = v); }
    public string ProportionalLimit { get => Mt.ProportionalLimit > 0 ? F(Mt.ProportionalLimit, MPa) : ""; set => Optional(value, MPa, (x, v) => x.ProportionalLimit = v); }
    public string Density { get => F(Mt.Density); set => Num(value, 1, (x, v) => x.Density = v); }
    public string Ultimate { get => F(Mt.UltimateStrength, MPa); set => Num(value, MPa, (x, v) => x.UltimateStrength = v); }
    /// <summary>α·10⁶, 1/°C.</summary>
    public string Alpha { get => F(Mt.ThermalExpansion, 1e-6); set => Num(value, 1e-6, (x, v) => x.ThermalExpansion = v); }
}

public sealed class LoadCaseRow : EntityRow<LoadCase>
{
    private readonly int _id;
    public LoadCaseRow(EditorDocument doc, int id) : base(doc) => _id = id;
    protected override LoadCase Locate(StructuralModel m) => m.LoadCases.First(c => c.Id == _id);
    protected override LoadCase Current => Ix.LoadCases[_id];
    public override string Key => _id.ToString();
    public int Id => _id;
    public string Name { get => Current.Name; set => Do(c => c.Name = value ?? ""); }
    public int Count => Current.Loads.Count;
    public bool SelfWeight { get => Current.SelfWeight; set => Do(c => c.SelfWeight = value); }
}

public sealed class CombinationRow : EntityRow<LoadCombination>
{
    private readonly int _id;
    public CombinationRow(EditorDocument doc, int id) : base(doc) => _id = id;
    protected override LoadCombination Locate(StructuralModel m) => m.Combinations.First(c => c.Id == _id);
    protected override LoadCombination Current => Ix.Combinations[_id];
    private LoadCombination C => Current;
    public override string Key => _id.ToString();
    public int Id => _id;
    public string Name { get => C.Name; set => Do(c => c.Name = value ?? ""); }

    /// <summary>Формула вида «1.1*1 + 1.2*2» (коэффициент * номер загружения).</summary>
    public string Formula
    {
        get => string.Join(" + ", C.Terms.Select(t => $"{t.Factor.ToString("0.###", Culture)}*{t.LoadCaseId}"));
        set
        {
            var terms = ParseFormula(value);
            // Только существующие загружения: иначе расчёт перестал бы выполняться.
            if (terms is null || terms.Any(t => !Ix.LoadCases.ContainsKey(t.LoadCaseId))) { Refresh(); return; }
            Do(c => c.Terms = terms);
        }
    }

    /// <summary>
    /// Формула сочетания: «k*номер» через «+» или «−», например «1.1*1 + 1.2*2 − 0.5*3»; «2» — то же, что «1*2».
    /// Знаки умножения: *, ×, ·. Повторы одного загружения складываются. null — формула неверна.
    /// </summary>
    public static List<CombinationTerm>? ParseFormula(string? text)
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
