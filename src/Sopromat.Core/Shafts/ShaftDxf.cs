using System.Globalization;
using System.Text;

namespace Sopromat.Core.Shafts;

/// <summary>
/// Эскиз вала в DXF (AutoCAD R12, ASCII) — для доработки в КОМПАС-3D, AutoCAD, nanoCAD, LibreCAD.
/// Слои: CONTOUR — контур (ступени, фаски, галтели дугами, шпоночные пазы в плане, канавки), AXIS — ось (штрихпунктир),
/// HIDDEN — отверстие (штриховая), DIM — размеры (цепочка длин, габарит, диаметры с посадками под подшипники,
/// радиусы галтелей) и надпись. Единицы — мм, ось вала — X, начало — левый торец. Кириллица — в кодировке
/// Windows-1251 (<c>$DWGCODEPAGE ANSI_1251</c>), знак диаметра — <c>%%c</c>.
/// </summary>
public static class ShaftDxf
{
    private const double Mm = 1e-3, TextH = 3.5, Arrow = 2.5;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Кодировка файла: Windows-1251 (для кириллицы в R12).</summary>
    public static Encoding FileEncoding
    {
        get
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1251);
        }
    }

    public static void Save(Shaft shaft, string path, ShaftResult? result = null) =>
        File.WriteAllText(path, Write(shaft, result), FileEncoding);

    /// <summary>Записать эскиз в поток (Windows-1251).</summary>
    public static void Write(Stream stream, Shaft shaft, ShaftResult? result = null)
    {
        var bytes = FileEncoding.GetBytes(Write(shaft, result));
        stream.Write(bytes, 0, bytes.Length);
    }

    private sealed class Writer
    {
        private readonly StringBuilder _b = new();
        public int Entities { get; private set; }

        public void Pair(int code, string value) => _b.Append(code).Append('\n').Append(value).Append('\n');
        public void Pair(int code, double value) => Pair(code, value.ToString("0.######", Inv));

        public void Line(string layer, double x1, double y1, double x2, double y2)
        {
            if (Math.Abs(x1 - x2) < 1e-9 && Math.Abs(y1 - y2) < 1e-9) return;
            Pair(0, "LINE"); Pair(8, layer); Pair(10, x1); Pair(20, y1); Pair(30, 0); Pair(11, x2); Pair(21, y2); Pair(31, 0);
            Entities++;
        }

        /// <summary>Дуга против часовой стрелки от угла a1 до a2 (градусы).</summary>
        public void Arc(string layer, double cx, double cy, double r, double a1, double a2)
        {
            if (r <= 1e-9) return;
            Pair(0, "ARC"); Pair(8, layer); Pair(10, cx); Pair(20, cy); Pair(30, 0); Pair(40, r); Pair(50, Norm(a1)); Pair(51, Norm(a2));
            Entities++;
        }

        public void Text(string layer, double x, double y, string text, double h = TextH, bool center = true, double angle = 0)
        {
            Pair(0, "TEXT"); Pair(8, layer); Pair(10, x); Pair(20, y); Pair(30, 0); Pair(40, h); Pair(1, text);
            if (angle != 0) Pair(50, angle);
            if (center) { Pair(72, "1"); Pair(11, x); Pair(21, y); Pair(31, 0); }
            Entities++;
        }

        private static double Norm(double a) { a %= 360; return a < 0 ? a + 360 : a; }
        public override string ToString() => _b.ToString();
    }

    public static string Write(Shaft s, ShaftResult? result = null) => Build(s, result).text;

    /// <summary>Текст DXF и число примитивов (для проверки).</summary>
    public static (string text, int entities) Build(Shaft s, ShaftResult? result = null)
    {
        if (s.Steps.Count == 0) throw new ArgumentException("У вала нет ступеней.");
        var e = new Writer();
        int n = s.Steps.Count;
        var x = new double[n + 1];
        for (int i = 0; i < n; i++) x[i + 1] = x[i] + s.Steps[i].Length / Mm;
        double L = x[n];
        var R = s.Steps.Select(st => st.Diameter / 2 / Mm).ToArray();
        // Ступень, на которой стоит точка вала (подшипник на стыке — на следующей ступени, в конце — на последней).
        int StepOf(double xm)
        {
            for (int i = 0; i < n; i++) if (xm * 1e3 < x[i + 1] - 1e-6) return i;
            return n - 1;
        }
        var topStart = new double[n];
        var topEnd = new double[n];
        for (int i = 0; i < n; i++) { topStart[i] = x[i]; topEnd[i] = x[i + 1]; }

        // Линия контура в верхней половине и её зеркальное отражение.
        void Both(double x1, double y1, double x2, double y2) { e.Line("CONTOUR", x1, y1, x2, y2); e.Line("CONTOUR", x1, -y1, x2, -y2); }
        void ArcBoth(double cx, double cy, double r, double a1, double a2) { e.Arc("CONTOUR", cx, cy, r, a1, a2); e.Arc("CONTOUR", cx, -cy, r, -a2, -a1); }
        // Вертикальная линия через всю высоту (торец, уступ, ребро фаски).
        void Across(double xx, double half) => e.Line("CONTOUR", xx, -half, xx, half);

        // Левый торец.
        double Chamfer(int i, double c) => Math.Clamp(c / Mm, 0, Math.Min(R[i] * 0.5, (x[i + 1] - x[i]) * 0.5));
        double c0 = Chamfer(0, s.Steps[0].ChamferLeft);
        Across(0, R[0] - c0);
        if (c0 > 0) { Both(0, R[0] - c0, c0, R[0]); Across(c0, R[0]); topStart[0] = c0; }
        // Правый торец.
        double cn = Chamfer(n - 1, s.Steps[^1].ChamferRight);
        Across(L, R[^1] - cn);
        if (cn > 0) { Both(L - cn, R[^1], L, R[^1] - cn); Across(L - cn, R[^1]); topEnd[^1] = L - cn; }

        // Переходы между ступенями: уступ, фаска на большей ступени, галтель на меньшей.
        for (int j = 1; j < n; j++)
        {
            double X = x[j], ra = R[j - 1], rb = R[j];
            double f = Math.Min(s.Steps[j - 1].FilletRight / Mm, 0.9 * (rb > ra ? x[j] - x[j - 1] : x[j + 1] - x[j]));
            if (Math.Abs(ra - rb) < 1e-9) continue;
            if (rb > ra)
            {
                double cb = Chamfer(j, s.Steps[j].ChamferLeft);
                f = Math.Min(f, rb - ra - cb);
                Across(X, rb - cb);
                if (cb > 0) { Both(X, rb - cb, X + cb, rb); Across(X + cb, rb); topStart[j] = X + cb; }
                if (f > 0) { ArcBoth(X - f, ra + f, f, 270, 360); topEnd[j - 1] = X - f; }
            }
            else
            {
                double ca = Chamfer(j - 1, s.Steps[j - 1].ChamferRight);
                f = Math.Min(f, ra - rb - ca);
                Across(X, ra - ca);
                if (ca > 0) { Both(X - ca, ra, X, ra - ca); Across(X - ca, ra); topEnd[j - 1] = X - ca; }
                if (f > 0) { ArcBoth(X + f, rb + f, f, 180, 270); topStart[j] = X + f; }
            }
            if (f > 0)
                e.Text("DIM", X + (rb > ra ? -f - 3 : f + 3), -(Math.Min(ra, rb) + f) - 5, "R" + F(f), TextH * 0.85);   // снизу: сверху — диаметры и шероховатость
        }
        // Образующие; канавки прерывают их.
        var grooves = s.Joints.Where(j => j.Kind == JointKind.RingGroove).Select(j => (a: j.Start / Mm, b: j.Start / Mm + j.Width / Mm)).OrderBy(g => g.a).ToList();
        for (int i = 0; i < n; i++)
        {
            double from = topStart[i];
            foreach (var g in grooves.Where(g => g.b > topStart[i] && g.a < topEnd[i]))
            {
                if (g.a > from) Both(from, R[i], g.a, R[i]);
                from = Math.Max(from, g.b);
            }
            if (topEnd[i] > from) Both(from, R[i], topEnd[i], R[i]);
        }

        // Отверстие — штриховая.
        for (int i = 0; i < n; i++)
            if (s.Steps[i].Bore > 0) { double rb = s.Steps[i].Bore / 2 / Mm; e.Line("HIDDEN", x[i], rb, x[i + 1], rb); e.Line("HIDDEN", x[i], -rb, x[i + 1], -rb); }

        // Ось.
        e.Line("AXIS", -5, 0, L + 5, 0);

        // Соединения: шпоночный паз — в плане (скруглённые концы у концевой фрезы), шлицы — линия впадин, канавка — вырез контура.
        foreach (var j in s.Joints)
        {
            double a = j.Start / Mm, b = j.End / Mm;
            double r = s.DiameterAt(Math.Clamp((j.Start + j.End) / 2, 0, s.Length - 1e-12)) / 2 / Mm;
            switch (j.Kind)
            {
                case JointKind.Keyway:
                {
                    double w = j.Width / Mm / 2;
                    if (j.Cutter == KeywayCutter.EndMill && b - a > 2 * w)
                    {
                        e.Line("CONTOUR", a + w, w, b - w, w); e.Line("CONTOUR", a + w, -w, b - w, -w);
                        e.Arc("CONTOUR", a + w, 0, w, 90, 270); e.Arc("CONTOUR", b - w, 0, w, 270, 90);
                    }
                    else
                    {
                        e.Line("CONTOUR", a, w, b, w); e.Line("CONTOUR", a, -w, b, -w); e.Line("CONTOUR", a, -w, a, w); e.Line("CONTOUR", b, -w, b, w);
                    }
                    e.Text("DIM", (a + b) / 2, w + 3, $"{F(j.Width / Mm)}x{F(j.Depth / Mm)}", TextH * 0.8);
                    break;
                }
                case JointKind.StraightSpline or JointKind.InvoluteSpline:
                {
                    double rr = r - j.Depth / Mm;
                    e.Line("CONTOUR", a, rr, b, rr); e.Line("CONTOUR", a, -rr, b, -rr);
                    e.Text("DIM", (a + b) / 2, r + 9, j.Kind == JointKind.StraightSpline ? "шлицы прямобочные" : "шлицы эвольвентные", TextH * 0.8);
                    break;
                }
                case JointKind.RingGroove:
                {
                    double rr = r - j.Depth / Mm, bb = a + j.Width / Mm;
                    foreach (int sgn in new[] { 1, -1 })
                    {
                        e.Line("CONTOUR", a, sgn * r, a, sgn * rr); e.Line("CONTOUR", bb, sgn * r, bb, sgn * rr); e.Line("CONTOUR", a, sgn * rr, bb, sgn * rr);
                    }
                    break;
                }
            }
        }

        // Размеры: цепочка длин ступеней и габарит — ниже вала.
        double rMax = R.Max();
        double y1 = -(rMax + 12), y2 = -(rMax + 24);
        void HDim(double xa, double xb, double y, string text)
        {
            e.Line("DIM", xa, y, xb, y);
            foreach (var (xx, dir) in new[] { (xa, 1), (xb, -1) })
            {
                e.Line("DIM", xx, y, xx + dir * Arrow, y + Arrow / 3);
                e.Line("DIM", xx, y, xx + dir * Arrow, y - Arrow / 3);
            }
            e.Text("DIM", (xa + xb) / 2, y + 1.2, text, TextH);
        }
        for (int i = 0; i <= n; i++) e.Line("DIM", x[i], -R[Math.Min(i, n - 1)] - 2, x[i], (i == 0 || i == n) ? y2 - 2 : y1 - 2);
        for (int i = 0; i < n; i++) HDim(x[i], x[i + 1], y1, F(x[i + 1] - x[i]));
        HDim(0, L, y2, F(L));

        // Диаметры — над ступенями; под подшипники — с посадкой.
        for (int i = 0; i < n; i++)
        {
            double mid = (x[i] + x[i + 1]) / 2;
            string fit = "";
            if (result is not null)
                foreach (var b in s.Bearings.Select((b, k) => (b, k)))
                    if (StepOf(b.b.X) == i && result.Bearings.FirstOrDefault(c => c.Index == b.k) is { } bc)
                        fit = " " + bc.ShaftFit;
            e.Line("DIM", mid, -R[i], mid, R[i]);
            foreach (var (yy, dir) in new[] { (-R[i], 1), (R[i], -1) })
            {
                e.Line("DIM", mid, yy, mid + Arrow / 3, yy + dir * Arrow);
                e.Line("DIM", mid, yy, mid - Arrow / 3, yy + dir * Arrow);
            }
            e.Text("DIM", mid - 1.5, R[i] + 3, $"%%c{F(R[i] * 2)}{fit}", TextH, center: false, angle: 90);
        }

        // Шероховатость: посадки под подшипники — Ra 0.8, под ступицы (шпонки, шлицы) — Ra 1.6, остальное — по обработке вала.
        double raRest = ShaftStandards.Ra(s.Design.Finish);
        for (int i = 0; i < n; i++)
        {
            double a = x[i] * Mm, b = x[i + 1] * Mm;
            double ra = s.Bearings.Any(br => StepOf(br.X) == i) ? 0.8
                : s.Joints.Any(j => j.Kind != JointKind.RingGroove && j.Start < b && j.End > a) ? 1.6 : 0;
            if (ra <= 0 || ra >= raRest) continue;
            double mid = (x[i] + x[i + 1]) / 2 + 4, top = R[i];
            // Знак по ГОСТ 2.309: «галочка» на поверхности и полка с числом.
            e.Line("DIM", mid - 2, top + 3.5, mid, top);
            e.Line("DIM", mid, top, mid + 4, top + 7);
            e.Line("DIM", mid + 4, top + 7, mid + 14, top + 7);
            e.Text("DIM", mid + 9, top + 8.5, "Ra " + F(ra), TextH * 0.8);
        }
        e.Text("DIM", L - 30, rMax + 22, $"Ra {F(raRest)} (остальное)", TextH, center: false);

        // Надпись.
        e.Text("DIM", 0, -(rMax + 40), $"{s.Name}. Материал: {s.Material.Name}. Sopromat", TextH, center: false);

        var h = new Writer();
        h.Pair(0, "SECTION"); h.Pair(2, "HEADER");
        h.Pair(9, "$ACADVER"); h.Pair(1, "AC1009");
        h.Pair(9, "$DWGCODEPAGE"); h.Pair(3, "ANSI_1251");
        h.Pair(9, "$EXTMIN"); h.Pair(10, -10); h.Pair(20, -(rMax + 45)); h.Pair(30, 0);
        h.Pair(9, "$EXTMAX"); h.Pair(10, L + 10); h.Pair(20, rMax + 30); h.Pair(30, 0);
        h.Pair(0, "ENDSEC");
        h.Pair(0, "SECTION"); h.Pair(2, "TABLES");
        h.Pair(0, "TABLE"); h.Pair(2, "LTYPE"); h.Pair(70, "3");
        void LType(string name, string desc, params double[] pattern)
        {
            h.Pair(0, "LTYPE"); h.Pair(2, name); h.Pair(70, "0"); h.Pair(3, desc); h.Pair(72, "65"); h.Pair(73, pattern.Length.ToString(Inv));
            h.Pair(40, pattern.Sum(Math.Abs));
            foreach (var p in pattern) h.Pair(49, p);
        }
        LType("CONTINUOUS", "Solid line");
        LType("CENTER", "Center ____ _ ____ _", 20, -3, 3, -3);
        LType("HIDDEN", "Hidden __ __ __", 6, -3);
        h.Pair(0, "ENDTAB");
        h.Pair(0, "TABLE"); h.Pair(2, "LAYER"); h.Pair(70, "4");
        void Layer(string name, int color, string ltype) { h.Pair(0, "LAYER"); h.Pair(2, name); h.Pair(70, "0"); h.Pair(62, color.ToString(Inv)); h.Pair(6, ltype); }
        Layer("CONTOUR", 7, "CONTINUOUS");
        Layer("AXIS", 1, "CENTER");
        Layer("HIDDEN", 8, "HIDDEN");
        Layer("DIM", 3, "CONTINUOUS");
        h.Pair(0, "ENDTAB");
        h.Pair(0, "ENDSEC");
        h.Pair(0, "SECTION"); h.Pair(2, "ENTITIES");
        string text = h + e.ToString() + "0\nENDSEC\n0\nEOF\n";
        return (text, e.Entities);
    }

    private static string F(double v) => Math.Round(v, 2).ToString("0.##", Inv);
}
