# Sopromat

Инженерный расчёт плоских стержневых систем: балки (в том числе неразрезные и защемлённые), рамы, фермы.
Метод перемещений (МКЭ). C# / .NET 8, настольное приложение на Avalonia.

## Готовая программа для Windows
В каждой сборке GitHub Actions (вкладка **Actions** → последний запуск → **Artifacts**) лежит
`Sopromat-win-x64` — один файл `Sopromat.exe`, установка .NET не требуется.

## Редактор
- Схема рисуется мышью (стержни цепочкой, узлы, опоры, шарниры, нагрузки) или вводится таблицами.
  Координаты можно ввести с клавиатуры: `6 0` — абсолютные, `@0 4` — от предыдущей точки.
- Привязка к сетке и узлам. Узел, поставленный на стержень, делит его, нагрузки при этом переносятся.
- Расчёт выполняется автоматически после каждого изменения; ошибки схемы видны в строке состояния.
- Эпюры N, Q, M (M — на растянутом волокне), деформированная схема, реакции; таблицы результатов и экспорт в CSV для Excel.
- Несколько загружений и сочетания с коэффициентами. Отмена и повтор без ограничений (Ctrl+Z / Ctrl+Y).
- Проверка прочности по допускаемым напряжениям: [σ] = σт / n, σ = |N|/A + |M|/W по огибающей всех загружений
  и сочетаний; коэффициент использования и фактический запас для каждого стержня, раскраска схемы,
  подбор наименьшего по массе профиля из сортамента (двутавры, швеллеры, трубы).
- Справочник материалов (Ст3, 20, 45, 40Х, 09Г2С, 12Х18Н10Т, Д16Т, АМг6) — типовые значения, уточняйте по сертификату.
- Горячие клавиши: V, B, N, S, H, F, P, Q, D — инструменты; 0–5 — вид; полный список — в «Справка → Клавиши».

## Структура
```
src/Sopromat.Core      ядро: модель, конечный элемент, сборка, решатель, усилия и прогибы. Без UI и файлового ввода-вывода
src/Sopromat.Project   формат проекта (*.sopromat.json) и примеры схем
src/Sopromat.Cli       консольный расчёт: solve / example / diagram
src/Sopromat.App       настольное приложение (Avalonia): редактор схемы, таблицы, эпюры
tests/Sopromat.Core.Tests  эталонные задачи с аналитическими ответами, операции редактирования
tests/Sopromat.App.Tests   UI-тесты без экрана (headless): построение схемы мышью, отрисовка
docs/conventions.md    оси, правила знаков, единицы
docs/roadmap.md        этапы
docs/development.md    работа в Rider (macOS) и Visual Studio (Windows)
```

## Быстрый старт
```bash
dotnet run --project src/Sopromat.App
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
