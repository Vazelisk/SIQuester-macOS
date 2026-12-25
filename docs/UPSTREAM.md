# Связь с оригинальным проектом

SIQuester для macOS основан на исходном коде [VladimirKhil/SI](https://github.com/VladimirKhil/SI) (лицензия MIT, © Владимир Хиль).

| | |
|---|---|
| Коммит оригинала | `5bddc15de7d5057176437b0eaece63938673835a` (19.12.2026) |
| Версия SIQuester в этом коммите | 6.10.0 |
| Структура папок | подмножество папок оригинала, поэтому изменения удобно сравнивать и переносить |

## Что взято из оригинала

| Проект | Назначение |
|---|---|
| `src/Common/SIPackages` | чтение и запись пакетов `.siq` |
| `src/Common/SIEngine`, `SIEngine.Core` | игровой движок (предпросмотр вопросов, проверка) |
| `src/Common/Notions`, `src/SIQuester/QTxtConverter` | импорт из текста, «викификация» |
| `src/Common/SIStorageService.ViewModel` | библиотека пакетов SIStorage |
| `src/Common/Utils` | вспомогательный код |
| `src/SIQuester/SIQuester.ViewModel` | вся логика редактора: документ, команды, отмена, импорт и экспорт |
| `src/SIQuester/SIQuester/Properties`, `wwwroot`, справка | переводы интерфейса, страница предпросмотра, руководство |

Новое: интерфейс `src/SIQuester/SIQuester.Avalonia` (вместо WPF) и инструменты упаковки `tools/macos`. Проекты, которых нет в списке ниже, не изменены.

## Изменённые файлы оригинала

Правки сделаны там, где код зависел от Windows или терял данные пользователя. Каждая группа закрыта тестами
(`PortRegressionTests`, `ArchiveTests`, `UnusualXmlTests`, `SnapshotTests`, `MediaStorageTests`, `SavingSafetyTests`, `RecoveryTests`, `RandomOperationsTests`, `YamlTests`).
Их можно предложить автору оригинала.

### Библиотека пакетов `SIPackages`

| Файлы | Что исправлено |
|---|---|
| `Package.cs`, `GlobalData.cs`, `SourceInfoList.cs`, `Serializers/*`, `FileHashInfoList.cs`, `Step.cs`, `StepParameter(s).cs`, `Question.cs`, `Helpers/TextHelper.cs` | Часть данных пропадала при чтении: сведения о пакете после `<global>`, шаги сценариев, параметры после пустых элементов. Нулевая сложность и расширенные сведения не сохранялись. Числа читаются и записываются одинаково при любых языковых настройках системы |
| `Round.cs`, `Script.cs` | Пустой раунд с типом (например, финал без тем) «проглатывал» следующий раунд после сохранения; то же с пустыми шагами сценария |
| `Package.cs`, `Question.cs`, `Script.cs` | Копия элемента теряла сценарий, идентификатор, язык, контакты, общие списки авторов и источников |
| `SIDocument.cs`, `SIDocumentSnapshot.cs`, `DataCollection.cs` | Запись пакета в фоне по снимку документа; хеши файлов пересчитываются после изменения медиа |
| `Containers/*` | Несохранённый архив копируется вместе с файлами; пустой контейнер отвечает «файла нет» вместо ошибки; повторяющиеся файлы, файлы с одинаковыми именами в разной записи и вложенные папки внутри архива не мешают замене и удалению; повреждённый файл не мешает сохранить остальное; пакет, сжатый вместе с папкой (так делает Finder), открывается и исправляется при сохранении; служебные файлы macOS (`__MACOSX`, `.DS_Store`) в пакет не попадают |
| `Helpers/SafeXmlWriter.cs` | Невидимые символы, недопустимые в XML, больше не делают сохранение невозможным |

### Логика редактора `SIQuester.ViewModel`

| Файлы | Что исправлено |
|---|---|
| `Workspaces/QDocument.cs` | Безопасное сохранение: временный файл, проверка, атомарная замена, работа в фоне без блокировки окна. Предупреждение, если файл изменила другая программа. Отмена учитывает все добавленные элементы. Присоединение пакетов, вставка и загрузка внешних файлов не путают файлы с одинаковыми именами. Файлы, которые нужны сценариям вопросов, не считаются лишними. Поиск не уводит в начало пакета, если ничего не найдено, и не показывает удалённые вопросы |
| `Workspaces/QDocument.cs`, `Workspaces/MainViewModel.cs`, `Helpers/AutoSaveStorage.cs`, `Model/MediaChanges.cs`, `Model/StorageChanges.cs` | Автосохранение новых пакетов и полное восстановление после сбоя, в том числе повторного. Если сам пакет недоступен, восстановление можно отложить; если его файл с тех пор изменился, открываются обе версии. Один файл открывается только в одной вкладке |
| `Helpers/FileMetadata.cs` | После сохранения у файла остаются права доступа, метки и комментарии Finder, дата создания |
| `Workspaces/Sidebar/MediaStorageViewModel.cs`, `MediaStorageSnapshot.cs`, `Helpers/TempFileUsage.cs` | Новый учёт медиафайлов: любые цепочки переименований, удалений, замен и отмен, в том числе после сохранения. Добавленные файлы копируются во временную папку, поэтому исходники можно перемещать и удалять |
| `Services/OperationsManager.cs`, `ComplexChangeManager.cs`, `Changes/CollectionChange.cs`, `Changes/SimplePropertyValueChange.cs`, `ShowmanCommentsViewModel.cs` | Вложенные группы изменений отменяются одним шагом. Добавленный ответ, автор или комментарий и его текст — тоже один шаг: после отмены в пакете не остаётся пустого правильного ответа, при котором игра засчитает любой |
| `Items/*.cs`, `StepParametersViewModel.cs`, `AnswersViewModel.cs`, `ContentItemsViewModel.cs`, `StepParameterViewModel.cs`, `NumericAnswerViewModel.cs`, `MediaOwnerViewModel.cs`, `Model/Utils.cs` | Смена типа вопроса и ответа, порядок вариантов, перемещение элементов, цены пустых вопросов, показ ошибок медиа рядом с элементом, выбор после удаления, возврат текстовых ответов после случайной смены типа, числа при любых настройках системы, скобки в списках «а) … б) …» |
| `Model/InfoOwnerData.cs`, `Workspaces/Dialogs/SelectThemesViewModel.cs`, `ExportViewModel.cs` | Копирование и экспорт вместе с ещё не сохранёнными медиафайлами, авторами и источниками |
| `Serializers/YamlSerializer.cs`, `SIQuester.ViewModel.csproj` | YAML без потерь; библиотека YamlDotNet обновлена до 18.1.2 (в старой версии известна уязвимость) |
| `PlatformSpecific/AppFolders.cs`, `Services/PackageTemplatesRepository.cs`, `Contracts/IPackageTemplatesRepository.cs`, `Helpers/PathHelper.cs`, `Model/AppSettings.cs`, `Workspaces/{Main,New,About}ViewModel.cs`, `Workspaces/Dialogs/{ExportHtml,QuestionPlay}ViewModel.cs`, `PlatformSpecific/PlatformManager.cs` | Данные пользователя хранятся в его библиотеке, а не рядом с программой; длинные пути и имена на кириллице |
| `Helpers/ContainsExtensions.cs`, `Helpers/FileNameComparer.cs` | Поиск без учёта регистра; естественный порядок файлов («кадр 2» перед «кадр 10») |
| `Helpers/ExceptionExtensions.cs`, `Properties/Resources*.resx`, `ItemsViewModel.cs`, `SourcesViewModel.cs`, `Workspaces/DocumentLoaderViewModel.cs` | Системные ошибки (нет места, нет доступа, файл занят) показываются на языке интерфейса; сообщение о повреждённом пакете не отправляет с ошибками этой версии к автору оригинала |
| `StorageContextViewModel.cs` | Список издателей загружается, только когда он понадобился: сам редактор в сеть не обращается |
| `Workspaces/ImportTextViewModel.cs` | Импортированный пакет считается несохранённым, и перед закрытием программа спрашивает о нём |

### Прочее

| Файлы | Что исправлено |
|---|---|
| `src/Common/Utils/Browser.cs` | Открытие ссылок и файлов средствами macOS |
| `src/Common/Utils/UI.cs` | Команда, вызванная в потоке интерфейса, выполняется сразу, а не после вызвавшего её кода |
| `src/SIQuester/SIQuester/Properties/Resources*.resx`, `Resources.Designer.cs` | Убран неиспользуемый значок формата `System.Drawing`; в английском интерфейсе «Undo» и «Redo» вместо «Cancel» и «Repeat»; в русском «Предпросмотр вопроса» вместо «Запустить вопрос» |

## Как перенести новую версию оригинала

1. Скопируйте перечисленные выше папки новой версии поверх существующих.
2. Верните изменённые файлы: `git diff` покажет правки этой версии.
3. Запустите `dotnet test SIQuester.slnx`: тесты покажут, что изменилось.
