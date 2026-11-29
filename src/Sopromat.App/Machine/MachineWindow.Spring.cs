using Avalonia.Controls;
using Sopromat.Core.Machine;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Machine;

/// <summary>Модуль «Детали машин»: цилиндрическая винтовая пружина сжатия.</summary>
public sealed partial class MachineWindow
{
    internal SpringResult? SpringResult { get; private set; }

    private Control SpringPage()
    {
        var p = new StackPanel { Spacing = 2 };
        p.Children.Add(Caption("Нагрузка и материал"));
        var mode = Choice(p, "Режим", new[] { "подобрать проволоку и витки", "проверить заданную пружину" });
        var f1 = Field(p, "Сила предварительного поджатия F1", "100", "Н");
        var f2 = Field(p, "Рабочая сила F2", "500", "Н");
        var h = Field(p, "Рабочий ход h (от F1 до F2)", "20", "мм");
        var c = Field(p, "Индекс c = D/d (подбор)", "7", "4…12, обычно 6…10");
        var tau = Field(p, "Допускаемое [τ]", "700", "МПа (65Г, 60С2А: 600…900)");
        var g = Field(p, "Модуль сдвига G", "78500", "МПа");
        p.Children.Add(Caption("Заданная пружина (для проверки)"));
        var d = Field(p, "Диаметр проволоки d", "4", "мм");
        var dm = Field(p, "Средний диаметр D", "28", "мм");
        var n = Field(p, "Число рабочих витков n", "6");

        var results = new StackPanel();
        List<ReportBlock> report = new();
        p.Children.Add(Btn("Отчёт PDF…", () => _ = SaveReport("Расчёт пружины сжатия", "Цилиндрическая винтовая пружина из круглой проволоки (ГОСТ 13765).", report)));

        _recalcs.Add(() =>
        {
            if (_selectedTab != 2) return;
            try
            {
                bool check = mode.SelectedIndex == 1;
                var input = new SpringInput
                {
                    F1 = V(f1), F2 = V(f2), Stroke = V(h, mm), Index = V(c), Allowable = V(tau, MPa), ShearModulus = V(g, MPa),
                    Spring = check ? new Spring(V(d, mm), V(dm, mm), V(n)) : null,
                };
                var r = SpringResult = Springs.Run(input);
                var s = r.Spring;
                var lines = new List<string>
                {
                    (r.Ok ? "✓ " : "✗ ") + (r.Designed ? $"Подобрано: d = {s.WireD / mm:0.##} мм, D = {s.MeanD / mm:0.#} мм, n = {s.Coils:0.#}"
                                                     : $"Пружина d = {s.WireD / mm:0.##} мм, D = {s.MeanD / mm:0.#} мм, n = {s.Coils:0.#}: " + (r.Ok ? "проходит" : "не проходит")),
                    $"τ2 = k·8·F2·D/(π·d³) = {r.Tau2 / MPa:0} МПа при [τ] = {r.Allowable / MPa:0} МПа; k (Уаль) = {r.Wahl:0.###}, c = {s.Index:0.##}",
                    $"Жёсткость {r.Stiffness / 1e3:0.###} Н/мм; деформации f1 = {r.F1Deflection / mm:0.##} мм, f2 = {r.F2Deflection / mm:0.##} мм, ход {(r.F2Deflection - r.F1Deflection) / mm:0.##} мм",
                    $"Полное число витков n1 = {s.Coils + 1.5:0.#}; длина сжатая до соприкосновения H3 = {r.SolidLength / mm:0.#} мм; свободная H0 = {r.FreeLength / mm:0.#} мм; шаг t = {r.Pitch / mm:0.##} мм",
                    $"Длина при F1: {(r.FreeLength - r.F1Deflection) / mm:0.#} мм, при F2: {(r.FreeLength - r.F2Deflection) / mm:0.#} мм",
                    (r.StabilityOk ? "✓ " : "✗ ") + $"Гибкость H0/D = {r.Slenderness:0.##}" + (r.StabilityOk ? " ≤ 2.6 — устойчива без оправки" : " > 2.6 — нужна оправка или стакан"),
                };
                if (!r.IndexOk) lines.Add("✗ Индекс D/d вне 4…12: пружину трудно навить или она слишком мягкая.");
                Show(results, lines);
                report = new List<ReportBlock>
                {
                    new("Исходные данные", new[]
                    {
                        $"F1 = {input.F1:0} Н, F2 = {input.F2:0} Н, ход h = {input.Stroke / mm:0.#} мм, [τ] = {input.Allowable / MPa:0} МПа, G = {input.ShearModulus / MPa:0} МПа.",
                        r.Designed ? $"Подбор при индексе c = {input.Index}." : "Проверка заданной пружины.",
                    }),
                    new("Результаты", lines.Skip(1).ToList()),
                    new("Вывод", new[] { lines[0].TrimStart('✓', '✗', ' ') }, Bad: !r.Ok),
                };
                Status(r.Ok ? "Пружина проходит." : "Пружина не проходит.", !r.Ok);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException)
            {
                Show(results, new[] { "✗ " + ex.Message });
                Status("Проверьте исходные данные: " + ex.Message, true);
            }
        });
        return Page(p, null, results);
    }
}
