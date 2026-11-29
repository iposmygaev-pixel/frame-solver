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

    protected void SetInt(string? text, Action<StructuralModel, int> apply)
    {
        if (int.TryParse(text?.Trim(), out int v)) Doc.Edit(m => apply(m, v));
        else Refresh();
    }

    protected static string F(double v, double scale = 1) => (v / scale).ToString("0.######", Culture);

    /// <summary>Разбирает «12: Название» → 12.</summary>
    protected static int? IdOf(string? item) =>
        item is not null && int.TryParse(item.Split(':')[0].Trim(), out int id) ? id : null;
}

public sealed class NodeRow : RowBase
{
    private readonly int _id;
    public NodeRow(EditorDocument doc, int id) : base(doc) => _id = id;
    private Node N => Ix.Nodes[_id];
    public override string Key => _id.ToString();

    public int Id => _id;
    public string X { get => F(N.X, SiLen); set => SetNumber(value, SiLen, (m, v) => m.Nodes.First(n => n.Id == _id).X = v); }
    public string Y { get => F(N.Y, SiLen); set => SetNumber(value, SiLen, (m, v) => m.Nodes.First(n => n.Id == _id).Y = v); }
    public string Support => Ix.SupportsByNode.GetValueOrDefault(_id) is { } s ? SupportRow.KindName(s) : "";
}

public sealed class BarRow : RowBase
{
    private readonly int _id;
    public BarRow(EditorDocument doc, int id) : base(doc) => _id = id;
    private Bar B => Ix.Bars[_id];
    private void Do(Action<Bar> a) => Doc.Edit(m => a(m.Bars.First(b => b.Id == _id)));
    public override string Key => _id.ToString();

    public int Id => _id;
    public string Start { get => B.StartNodeId.ToString(); set => SetNode(value, start: true); }
    public string End { get => B.EndNodeId.ToString(); set => SetNode(value, start: false); }

    /// <summary>Принимает только существующий узел, отличный от другого конца стержня.</summary>
    private void SetNode(string? text, bool start)
    {
        if (!int.TryParse(text?.Trim(), out int id) || M.Nodes.All(n => n.Id != id) ||
            id == (start ? B.EndNodeId : B.StartNodeId))
        {
            Refresh();
            return;
        }
        Do(b => { if (start) b.StartNodeId = id; else b.EndNodeId = id; });
    }
    public string Length => Ix.TryGeometry(B, out _) ? F(Ix.Length(B), SiLen) : "—";
    public string Section
    {
        get => Ix.Sections.GetValueOrDefault(B.SectionId) is { } s ? $"{s.Id}: {s.Name}" : $"{B.SectionId}: ?";
        set { if (IdOf(value) is { } id) Do(b => b.SectionId = id); }
    }
    public string Material
    {
        get => Ix.Materials.GetValueOrDefault(B.MaterialId) is { } s ? $"{s.Id}: {s.Name}" : $"{B.MaterialId}: ?";
        set { if (IdOf(value) is { } id) Do(b => b.MaterialId = id); }
    }
    public string Mu { get => F(B.BucklingFactor); set => SetNumber(value, 1, (m, v) => m.Bars.First(b => b.Id == _id).BucklingFactor = v); }
    public bool StartHinge { get => B.StartHinge; set => Do(b => b.StartHinge = value); }
    public bool EndHinge { get => B.EndHinge; set => Do(b => b.EndHinge = value); }
}

public sealed class SupportRow : RowBase
{
    private readonly int _node;
    public SupportRow(EditorDocument doc, int node) : base(doc) => _node = node;
    private Support S => Ix.SupportsByNode[_node];
    private void Do(Action<Support> a) => Doc.Edit(m => a(m.Supports.First(s => s.NodeId == _node)));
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
    public string Angle { get => F(S.Angle); set => SetNumber(value, 1, (m, v) => m.Supports.First(s => s.NodeId == _node).Angle = v); }
    public string SpringX { get => F(S.SpringX, SiSpring); set => SetNumber(value, SiSpring, (m, v) => m.Supports.First(s => s.NodeId == _node).SpringX = v); }
    public string SpringY { get => F(S.SpringY, SiSpring); set => SetNumber(value, SiSpring, (m, v) => m.Supports.First(s => s.NodeId == _node).SpringY = v); }
    public string SpringRz { get => F(S.SpringRz, SiRotSpring); set => SetNumber(value, SiRotSpring, (m, v) => m.Supports.First(s => s.NodeId == _node).SpringRz = v); }
}

/// <summary>Строка нагрузки: загружение + индекс в списке нагрузок.</summary>
public abstract class LoadRow<T> : RowBase where T : Load
{
    protected LoadRow(EditorDocument doc, int caseId, int index) : base(doc) { CaseId = caseId; Index = index; }
    public int CaseId { get; }
    public int Index { get; }
    public override string Key => $"{CaseId}/{Index}";
    protected T L => (T)Ix.LoadCases[CaseId].Loads[Index];
    protected void Do(Action<T> a) => Doc.Edit(m => a((T)m.LoadCases.First(c => c.Id == CaseId).Loads[Index]));
    protected void Num(string? text, double scale, Action<T, double> a)
    {
        if (TryParse(text, out double v)) Do(l => a(l, v * scale)); else Refresh();
    }
}

public sealed class NodalLoadRow : LoadRow<NodalLoad>
{
    public NodalLoadRow(EditorDocument d, int c, int i) : base(d, c, i) { }
    public string Node { get => L.NodeId.ToString(); set { if (int.TryParse(value, out int v)) Do(l => l.NodeId = v); else Refresh(); } }
    public string Fx { get => F(L.Fx, SiForce); set => Num(value, SiForce, (l, v) => l.Fx = v); }
    public string Fy { get => F(L.Fy, SiForce); set => Num(value, SiForce, (l, v) => l.Fy = v); }
    public string Mz { get => F(L.Mz, SiMoment); set => Num(value, SiMoment, (l, v) => l.Mz = v); }
}

public sealed class PointLoadRow : LoadRow<BarPointLoad>
{
    public PointLoadRow(EditorDocument d, int c, int i) : base(d, c, i) { }
    public string Bar { get => L.BarId.ToString(); set { if (int.TryParse(value, out int v)) Do(l => l.BarId = v); else Refresh(); } }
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

    public string Bar { get => L.BarId.ToString(); set { if (int.TryParse(value, out int v)) Do(l => l.BarId = v); else Refresh(); } }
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

public sealed class SectionRow : RowBase
{
    private readonly int _id;
    public SectionRow(EditorDocument doc, int id) : base(doc) => _id = id;
    private Section S => Ix.Sections[_id];
    public override string Key => _id.ToString();
    public int Id => _id;
    public string Name { get => S.Name; set => Doc.Edit(m => m.Sections.First(s => s.Id == _id).Name = value ?? ""); }
    public string A { get => F(S.A, SiArea); set => SetNumber(value, SiArea, (m, v) => m.Sections.First(s => s.Id == _id).A = v); }
    public string I { get => F(S.I, SiInertia); set => SetNumber(value, SiInertia, (m, v) => m.Sections.First(s => s.Id == _id).I = v); }
    public string IMin { get => S.IMin > 0 ? F(S.IMin, SiInertia) : ""; set { if (string.IsNullOrWhiteSpace(value)) Doc.Edit(m => m.Sections.First(s => s.Id == _id).IMin = 0); else SetNumber(value, SiInertia, (m, v) => m.Sections.First(s => s.Id == _id).IMin = v); } }
    public string W { get => F(S.W, SiW); set => SetNumber(value, SiW, (m, v) => m.Sections.First(s => s.Id == _id).W = v); }
    public int Used => M.Bars.Count(b => b.SectionId == _id);   // только для таблицы сечений (их мало)
}

public sealed class MaterialRow : RowBase
{
    private readonly int _id;
    public MaterialRow(EditorDocument doc, int id) : base(doc) => _id = id;
    private Material Mt => Ix.Materials[_id];
    public override string Key => _id.ToString();
    public int Id => _id;
    public string Name { get => Mt.Name; set => Doc.Edit(m => m.Materials.First(s => s.Id == _id).Name = value ?? ""); }
    public string E { get => F(Mt.E, MPa); set => SetNumber(value, MPa, (m, v) => m.Materials.First(s => s.Id == _id).E = v); }
    public string Yield { get => F(Mt.YieldStrength, MPa); set => SetNumber(value, MPa, (m, v) => m.Materials.First(s => s.Id == _id).YieldStrength = v); }
    public string ProportionalLimit { get => Mt.ProportionalLimit > 0 ? F(Mt.ProportionalLimit, MPa) : ""; set { if (string.IsNullOrWhiteSpace(value)) Doc.Edit(m => m.Materials.First(s => s.Id == _id).ProportionalLimit = 0); else SetNumber(value, MPa, (m, v) => m.Materials.First(s => s.Id == _id).ProportionalLimit = v); } }
    public string Density { get => F(Mt.Density); set => SetNumber(value, 1, (m, v) => m.Materials.First(s => s.Id == _id).Density = v); }
    public string Ultimate { get => F(Mt.UltimateStrength, MPa); set => SetNumber(value, MPa, (m, v) => m.Materials.First(s => s.Id == _id).UltimateStrength = v); }
}

public sealed class LoadCaseRow : RowBase
{
    private readonly int _id;
    public LoadCaseRow(EditorDocument doc, int id) : base(doc) => _id = id;
    public override string Key => _id.ToString();
    public int Id => _id;
    public string Name { get => Ix.LoadCases[_id].Name; set => Doc.Edit(m => m.LoadCases.First(c => c.Id == _id).Name = value ?? ""); }
    public int Count => Ix.LoadCases[_id].Loads.Count;
    public bool SelfWeight { get => Ix.LoadCases[_id].SelfWeight; set => Doc.Edit(m => m.LoadCases.First(c => c.Id == _id).SelfWeight = value); }
}

public sealed class CombinationRow : RowBase
{
    private readonly int _id;
    public CombinationRow(EditorDocument doc, int id) : base(doc) => _id = id;
    private LoadCombination C => Ix.Combinations[_id];
    public override string Key => _id.ToString();
    public int Id => _id;
    public string Name { get => C.Name; set => Doc.Edit(m => m.Combinations.First(c => c.Id == _id).Name = value ?? ""); }

    /// <summary>Формула вида «1.1*1 + 1.2*2» (коэффициент * номер загружения).</summary>
    public string Formula
    {
        get => string.Join(" + ", C.Terms.Select(t => $"{t.Factor.ToString("0.###", Culture)}*{t.LoadCaseId}"));
        set
        {
            var terms = ParseFormula(value);
            if (terms is null) { Refresh(); return; }
            Doc.Edit(m => m.Combinations.First(c => c.Id == _id).Terms = terms);
        }
    }

    public static List<CombinationTerm>? ParseFormula(string? text)
    {
        var result = new List<CombinationTerm>();
        foreach (var part in (text ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = part.Replace('×', '*').Replace('·', '*').Split('*', StringSplitOptions.TrimEntries);
            if (p.Length == 1 && int.TryParse(p[0], out int only)) result.Add(new CombinationTerm(only, 1));
            else if (p.Length == 2 && TryParse(p[0], out double k) && int.TryParse(p[1], out int id)) result.Add(new CombinationTerm(id, k));
            else return null;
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
