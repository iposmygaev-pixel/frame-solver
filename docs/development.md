# Разработка: Rider (macOS) и Visual Studio (Windows)

Решение одно — `Sopromat.sln`, оно открывается в обеих средах без дополнительной настройки.

## Что установить
- **.NET SDK 8.0** или новее: <https://dotnet.microsoft.com/download>.
  `global.json` требует не ниже 8.0.100 и разрешает более новые версии (9, 10, 11…).
  Отдельно ставить .NET 8 не нужно: проекты собраны с `RollForward=LatestMajor`
  и запускаются на самой новой установленной версии .NET.
- **Windows:** Visual Studio 2022 (17.8+) с нагрузкой «Разработка классических приложений .NET».
  Для предпросмотра разметки `.axaml` — расширение *Avalonia for Visual Studio* (необязательно).
- **macOS:** JetBrains Rider 2023.3+. Для предпросмотра `.axaml` — плагин *AvaloniaRider* (необязательно).
  Работает и на Apple Silicon, и на Intel.

## Запуск
Профили запуска лежат в `Properties/launchSettings.json` проектов — их показывают и VS, и Rider:

| Проект | Профиль | Что делает |
|---|---|---|
| Sopromat.App | `Sopromat` | Редактор с пустым проектом |
| Sopromat.App | `Sopromat — открыть пример рамы` | Редактор с `examples/frame.sopromat.json` |
| Sopromat.Cli | `Расчёт примера рамы` | Консольный расчёт примера |
| Sopromat.Cli | `Эпюра M, пример балки, стержень 2` | Точки эпюры в CSV |

- **Visual Studio:** `Sopromat.App` — первый проект решения и запускается по F5 по умолчанию.
  Профиль выбирается в выпадающем списке рядом с кнопкой запуска.
- **Rider:** конфигурации появляются в списке запуска автоматически (из launchSettings);
  выберите `Sopromat.App: Sopromat` и нажмите ▶.

Пути вида `examples/...` в профилях работают в обеих средах: программа ищет файл
от рабочего каталога и, если не нашла, — вверх от папки сборки.

Из терминала (одинаково на обеих ОС):
```bash
dotnet run --project src/Sopromat.App
```
```bash
dotnet run --project src/Sopromat.Cli --launch-profile "Расчёт примера рамы"
```

## Тесты
- VS: *Test → Test Explorer*; Rider: окно *Unit Tests* (или правый щелчок по решению → *Run Unit Tests*).
- Терминал: `dotnet test`.
- `Sopromat.App.Tests` — UI-тесты без экрана (Avalonia Headless). Чтобы сохранить скриншоты,
  задайте переменную окружения `SOPROMAT_SCREENSHOTS` — путь к папке.

## Клавиши на macOS
В программе команды работают через ⌘ (Cmd) вместо Ctrl: ⌘Z / ⌘⇧Z, ⌘S, ⌘O, ⌘N, ⌘F.
Удаление выделенного — клавиша *delete* (Backspace). Сдвиг схемы — правая кнопка
(двумя пальцами на трекпаде) с перетаскиванием, масштаб — прокрутка.

## Общие настройки
- `.editorconfig` — отступы, кодировка UTF-8, стиль C#; учитывается обеими средами.
- `.gitattributes` — переводы строк: в репозитории LF, при checkout — как принято в ОС
  (Windows получает CRLF, macOS — LF), поэтому изменения не «перекрашивают» весь файл.
- `Directory.Build.props` — общие для всех проектов параметры сборки (net8.0, nullable, предупреждения как ошибки).
- Папки `.vs/` и `.idea/` (личные настройки сред) в репозиторий не попадают.

## Сборка exe для Windows
CI собирает `Sopromat.exe` автоматически. Вручную (на любой ОС):
```bash
dotnet publish src/Sopromat.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```
Для Mac (Apple Silicon) — `-r osx-arm64`, для Intel — `-r osx-x64`; результат запускается из терминала (`./publish/Sopromat`).

## Примеры
Файлы `examples/*.sopromat.json` генерируются из кода (`Sopromat.Project/Examples.cs`); тест следит,
чтобы они не отставали. После изменения примеров:
```bash
dotnet run --project src/Sopromat.Cli -- example frame examples/frame.sopromat.json
```

## Устройство кода
- `Sopromat.Core` — расчёт без UI и ввода-вывода:
  - `Model/` — модель, `ModelIndex` (поиск по номерам за O(1)), `LoadGeometry` (направления и оси нагрузок — только здесь);
  - `Analysis/` — конечный элемент, сборка, ленточный решатель Холецкого с перенумерацией узлов (обратный Катхилл–Макки);
  - `Results/` — усилия и перемещения в сечениях; `Design/` — проверка прочности и подбор профиля; `Editing/` — операции редактирования.
- `Sopromat.App` — интерфейс. Главное окно разбито по ответственности:
  `MainWindow.axaml.cs` (состояние, обновление), `.Ribbon.cs` (лента: вкладки и группы команд),
  `.Tools.cs` (текущий инструмент и его параметры), `.Tables.cs` (таблицы узлов и стержней), `.Results.cs` (таблицы результатов, прочность, устойчивость),
  `.Workflow.cs` (шаги работы `WorkStep`, статусы, подсказка на схеме; ключи — `PanelKey`), `.ObjectTree.cs` (дерево модели:
  пункты `TreeSpec` с ключами `ObjectKey`, переиспользование `TreeViewItem`), `.Details.cs` («Подробности» папок, загружений, сочетаний),
  `.ObjectDialogs.cs` (окна параметров объектов и удаление из дерева), `.Commands.cs` (клавиатура, файлы, меню).
- Окна параметров строятся на `Dialogs.Form`; в тестах ответ окна подставляется через `Dialogs.TestAnswer`.
- `Tables/Rows.cs` — строки редактируемых таблиц (узлы, стержни, устойчивость) и справочники интерфейса
  (`SupportNames`, `LoadDirections`, `CombinationFormula`). Строка объекта модели наследует `EntityRow<T>`:
  `Locate` находит объект в модели, `Num`/`Optional`/`Ref` разбирают ввод (число в единицах проекта, пустое поле,
  номер существующего узла или стержня). Любая запись идёт через `EditorDocument.Edit` — undo и пересчёт.
  Холст: `SchemeView.cs` (ввод, привязка), `.Render.cs` (модель), `.Results.cs` (эпюры, прочность).
- Все изменения модели из интерфейса — только через `EditorDocument.Edit` (отмена, пересчёт, откат при ошибке).
- История отмены (`Sopromat.Project/ModelHistory`) хранит только изменившиеся объекты модели (узел, стержень,
  загружение целиком и т. п.), а не копии всей модели: 300 шагов на модели из 1271 узла — ~50 КБ.
- Модели от `EditorDocument.BackgroundThresholdDof` (1500 степеней свободы) считаются в фоне на копии модели;
  результат, устаревший из-за новой правки, отбрасывается. Сводки по стержням (`BarSummary`) — тоже в фоне.

## Иконки
`src/Sopromat.App/Icons.cs`: иконки в стиле CAD — 1–3 цвета, сетка 24×24, залитые контуры.
Каждая иконка — набор слоёв `IconLayer` с цветовой ролью `Tone`:
серый — основа, синий — главный элемент, янтарный — нагрузки и действия, красный — удаление, зелёный — реакции.
Бейдж (плюс, карандаш, стрелка) — уменьшенный слой в правом нижнем углу.
Общие формы — Material Design Icons (`@mdi/svg`, Apache 2.0, класс `Mdi`, см. `THIRD-PARTY-NOTICES.md`);
предметные значки (опоры, шарнир, нагрузки, эпюры) нарисованы в той же сетке.
Новую форму MDI можно взять с https://pictogrammers.com/library/mdi/ (атрибут `d` из SVG).

## Готовая программа (один файл, без установки .NET)

Профили публикации лежат в `src/Sopromat.App/Properties/PublishProfiles`: `win-x64`, `osx-arm64` (Apple M1…),
`osx-x64` (Intel Mac). Rider — правой кнопкой по Sopromat.App → Publish; Visual Studio — «Опубликовать».
Из командной строки:

    dotnet publish src/Sopromat.App -p:PublishProfile=win-x64

Результат — `publish/win-x64/Sopromat.exe` (≈ 90 МБ, всё внутри). CI собирает такие же файлы на каждый коммит:
вкладка Actions → последний запуск → Artifacts (`Sopromat-win-x64`, `Sopromat-osx-arm64`).
На macOS файл из архива без подписи: при первом запуске — правой кнопкой → «Открыть»
или `xattr -d com.apple.quarantine Sopromat`.

## Модуль «Вал»

- `Sopromat.Core/Shafts`: `Shaft` (ступени, соединения, опоры, нагрузки, параметры проверки), `ShaftAnalysis`
  (две плоскости изгиба через `StaticAnalysis`, кручение по равновесию, расчётные сечения, запасы),
  `StressConcentration` (галтели по Петерсону, табличные коэффициенты соединений, масштаб, шероховатость).
- `Sopromat.Project/ShaftFile.cs`: формат `*.shaft.json`, пример вала редуктора (`examples/gearbox.shaft.json`).
- `Sopromat.App/Shafts`: окно модуля, документ с отменой (снимки JSON), отрисовка вала и эпюр, строки таблиц, отчёт PDF.

## Установщик для Windows

`installer/Sopromat.iss` — скрипт Inno Setup 6: программа, примеры, ярлыки в «Пуске» и на рабочем столе,
пункт «Открыть с помощью → Sopromat» для `.json` (без перехвата всех JSON-файлов), удаление через «Программы и компоненты».
Ставится и без прав администратора (только для текущего пользователя).

    dotnet publish src/Sopromat.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\Sopromat.iss

Результат — `installer/Output/Sopromat-setup.exe`. CI собирает его на каждый коммит (артефакт `Sopromat-setup`).

## Модуль «Детали машин»

`Sopromat.Core/Machine`: `Bolts` (группа болтов: сдвиг, момент в плоскости стыка, отрыв; с зазором и призонные;
резьбы ГОСТ 24705, классы прочности), `Welds` (группа угловых швов по биссекторному сечению, стыковой шов),
`Springs` (пружины сжатия: проверка и подбор). Окно — `Sopromat.App/Machine`.
