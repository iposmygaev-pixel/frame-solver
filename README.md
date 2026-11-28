# Sopromat

Инженерный расчёт плоских стержневых систем: балки (в том числе неразрезные и защемлённые), рамы, фермы.
Метод перемещений (МКЭ). C# / .NET 8, настольное приложение (Avalonia, этап 2).

## Структура
```
src/Sopromat.Core      ядро: модель, конечный элемент, сборка, решатель, усилия и прогибы. Без UI и файлового ввода-вывода
src/Sopromat.Project   формат проекта (*.sopromat.json) и примеры схем
src/Sopromat.Cli       консольный расчёт: solve / example / diagram
tests/                 эталонные задачи с аналитическими ответами
docs/conventions.md    оси, правила знаков, единицы
docs/roadmap.md        этапы
```

## Быстрый старт
```bash
dotnet test
dotnet run --project src/Sopromat.Cli -- solve examples/frame.sopromat.json
dotnet run --project src/Sopromat.Cli -- diagram examples/beam.sopromat.json --bar 2 --q M
```

## Использование ядра из кода
```csharp
var m = new StructuralModel();
var steel = m.AddMaterial("С245", 2.06e11);
var i20 = m.AddSection(new Section(0, "I20", 26.8e-4, 1840e-8));
var a = m.AddNode(0, 0); var b = m.AddNode(6, 0);
var bar = m.AddBar(a, b, steel, i20);
m.AddSupport(Support.Pinned(a.Id));
m.AddSupport(Support.Roller(b.Id));
m.AddLoadCase("Постоянная").Add(BarDistributedLoad.Uniform(bar.Id, -10e3));

var res = StaticAnalysis.Run(m).LoadCases[0];
double mMax = res.Bars[bar.Id].Extremes(Quantity.M).Max;   // 45 000 Н·м
```
