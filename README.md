# SIQuester для macOS

Редактор пакетов `.siq` для [SIGame](https://vladimirkhil.com/si/game) на Mac. Windows, Wine и виртуальные машины ему не нужны.

Это неофициальная версия [SIQuester](https://vladimirkhil.com/si/siquester) Владимира Хиля. Логика редактора и библиотека пакетов взяты из
[исходного кода оригинала](https://github.com/VladimirKhil/SI), интерфейс написан заново на [Avalonia](https://avaloniaui.net).
Пакеты полностью совместимы с SIQuester и SIGame для Windows.

GitHub собирает программу, запускает её и прогоняет тесты на настоящих Mac с Intel и Apple Silicon. Люди на Mac ею ещё не пользовались: что проверено и что нет, написано в [отчёте о тестах](docs/TESTING.md).

![Дерево пакета](docs/images/tree.png)

*[English summary](#english) is at the end of the page.*

## Установка

Скачайте файл для своего Mac:

| Mac | Файл |
|---|---|
| Apple Silicon (M1 и новее) | [SIQuester-1.1.0-Apple-Silicon.dmg](https://github.com/Vazelisk/SIQuester-macOS/releases/download/v1.1.0/SIQuester-1.1.0-Apple-Silicon.dmg) |
| Intel | [SIQuester-1.1.0-Intel.dmg](https://github.com/Vazelisk/SIQuester-macOS/releases/download/v1.1.0/SIQuester-1.1.0-Intel.dmg) |

Какой у вас Mac: меню Apple (яблоко в левом верхнем углу экрана) → «Об этом Mac». Если указан чип Apple, нужен первый файл,
если процессор Intel, второй. Все версии лежат на странице [Releases](https://github.com/Vazelisk/SIQuester-macOS/releases).

1. Откройте `.dmg` и перетащите **SIQuester** на папку **Applications** («Программы»).
2. Запустите SIQuester из «Программ». macOS его остановит: «Файл «SIQuester» не был открыт. Apple не удалось подтвердить,
   что файл «SIQuester» не содержит вредоносного ПО…». Так macOS 15 и новее встречает все программы без платного сертификата Apple.
   Нажмите серую кнопку **«Готово»**. Синюю кнопку «Переместить в Корзину» не нажимайте: она удалит программу.
3. Откройте **Системные настройки → Конфиденциальность и безопасность** и прокрутите вниз до раздела «Безопасность».
   Рядом с сообщением, что SIQuester заблокирован, нажмите **«Все равно открыть»**.
4. macOS предупредит ещё раз. Снова нажмите **«Все равно открыть»** и введите пароль от Mac или приложите палец к Touch ID.

Программа запустится, и дальше она открывается как обычно. Повторить это нужно будет только для новой версии.

- Кнопка «Все равно открыть» появляется после попытки запуска и видна около часа. Если её нет, запустите SIQuester ещё раз и вернитесь в настройки.
  В некоторых версиях macOS она называется «Подтвердить вход».
- Если macOS так же остановит сам файл `.dmg`, разрешите его тем же способом.
- На macOS 14 и более ранних проще: щёлкните по SIQuester в «Программах» с нажатой клавишей Control, выберите «Открыть» и ещё раз «Открыть».
- Если macOS пишет, что приложение повреждено, откройте «Терминал» («Программы» → «Утилиты»), вставьте команду, нажмите Return и запустите SIQuester снова:

```bash
xattr -dr com.apple.quarantine /Applications/SIQuester.app
```

Когда программа впервые обратится к папке «Документы», «Загрузки» или к Рабочему столу, macOS спросит разрешение: согласитесь.

Требуется macOS 12 или новее, проверена программа на macOS 15.
Для работы с пакетами интернет не нужен. Файлы `.siq` открываются двойным щелчком.

## Возможности

Полный список с отличиями от Windows-версии: [docs/FEATURES.md](docs/FEATURES.md).

- Создание, открытие и сохранение пакетов; раунды, темы, вопросы и ответы; все типы вопросов и ответов оригинала.
- Два вида пакета: дерево с редакторами и плитки, как в игре.
- Изображения, звук, видео, HTML и текст; время показа, порядок, совместный показ, размещение.
- Предпросмотр вопроса на настоящем игровом табло.
- Отмена и повтор любых действий, автосохранение и восстановление после сбоя.
- Проверка правописания: русский и английский словари, встроенные в macOS.
- Перетаскивание вопросов, тем, кадров и файлов из Finder, в том числе между пакетами.
- Импорт из текста, XML, YAML, базы вопросов и библиотеки SIStorage; экспорт в PDF, DOCX, RTF, HTML, TXT, YAML, CSV.
- Русский и английский интерфейс, светлая и тёмная темы.

Чего нет в оригинале:

- **Массовое редактирование**: стоимости, типы, время показа, ответы, авторы и названия сразу у многих вопросов, с предварительным списком изменений.
- **Полная проверка пакета**: 70 правил и поиск опечаток, переход к месту ошибки и безопасные исправления одной кнопкой.
- **Поиск фильма**: по названию в ответе программа находит фильм в справочнике Wikidata и дописывает оригинальное и английское названия, а если нужно, и год.
- **Кадры из видео**: из фильмов или целой папки фильмов сами собираются вопросы «угадай по кадрам».
- **Мастер «Пакет из папки с медиа»**: из папки с готовыми кадрами, постеров и списка ответов получается пакет.
- **Мастер «Пакет из таблицы»**: вопросы из файла CSV или ячеек, скопированных из Numbers, Excel и Google Таблиц, и обратная выгрузка в CSV.
- **Найти и заменить** во всех текстах пакета, в том числе регулярными выражениями.
- **Уменьшение размера медиа**, поиск одинаковых и неиспользуемых файлов.

| Плитки с панелью правки | Предпросмотр вопроса |
|---|---|
| ![Плитки](docs/images/tiles.png) | ![Предпросмотр](docs/images/preview.png) |

| Кадры из видео | Пакет из папки с медиа |
|---|---|
| ![Кадры из видео](docs/images/frames.png) | ![Пакет из папки с медиа](docs/images/wizard.png) |

| Массовое редактирование | Проверка пакета |
|---|---|
| ![Массовое редактирование](docs/images/bulk.png) | ![Проверка пакета](docs/images/check.png) |

## Сборка из исходного кода

Нужен [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
# Запуск для разработки (macOS, Windows или Linux)
dotnet run --project src/SIQuester/SIQuester.Avalonia

# Тесты: весь интерфейс проверяется около получаса
dotnet test SIQuester.slnx

# Приложение и .dmg на Mac: стандартные средства Apple, Xcode не нужен
bash tools/macos/build.sh

# То же на Windows или Linux: свой упаковщик, без инструментов Apple
pip install pycdlib
python tools/macos/package.py
```

В репозитории есть готовый сценарий GitHub Actions (`.github/workflows/macos.yml`): он собирает образы, проверяет запуск и прогоняет короткие тесты
на настоящих Mac с Apple Silicon и Intel.

| Папка | Содержимое |
|---|---|
| `src/SIQuester/SIQuester.Avalonia` | интерфейс для macOS, инструменты и мастера |
| `src/SIQuester/SIQuester.ViewModel`, `src/Common` | код оригинала с исправлениями, см. [docs/UPSTREAM.md](docs/UPSTREAM.md) |
| `test` | тесты оригинала и новые |
| `tools/macos` | сборка `.app` и `.dmg` |

Что и как проверялось: [docs/TESTING.md](docs/TESTING.md). Идеи на будущее: [docs/IDEAS.md](docs/IDEAS.md).

## Лицензия

[MIT](LICENSE), как у оригинала. SIQuester и SIGame © Владимир Хиль. Лицензии использованных библиотек показывает страница «О программе»,
их файлы лежат в папках `src/SIQuester/SIQuester.Avalonia/Licenses` и `src/SIQuester/SIQuester/licenses`.

Ошибки этой версии не относятся к автору оригинальной программы: пожалуйста, сообщайте о них в этом репозитории.

## English

SIQuester for macOS is an unofficial native version of [SIQuester](https://vladimirkhil.com/si/siquester), the editor of SIGame question packages (`.siq`).
It is made for Apple Silicon and Intel Macs, needs no Windows, Wine or virtual machines and creates packages that are fully compatible with
the original SIQuester and SIGame. The editing logic comes from the [original source code](https://github.com/VladimirKhil/SI) by Vladimir Khil (MIT),
the interface is rewritten with Avalonia. GitHub builds the application, starts it and runs the tests on real Intel and Apple Silicon Macs, but nobody has worked with it on a Mac yet.
Packages are edited without the Internet. It is needed only for the film search (⌘L, Wikidata), online libraries, question statistics and generation, and for files linked by URL.

**Installation:** download the application for [Apple Silicon](https://github.com/Vazelisk/SIQuester-macOS/releases/download/v1.1.0/SIQuester-1.1.0-Apple-Silicon.dmg) (M1 and later) or [Intel](https://github.com/Vazelisk/SIQuester-macOS/releases/download/v1.1.0/SIQuester-1.1.0-Intel.dmg). All versions are on the [Releases](https://github.com/Vazelisk/SIQuester-macOS/releases) page.

1. Open the `.dmg` and drag SIQuester to Applications.
2. Start SIQuester. macOS 15 and later stops it: “SIQuester” Not Opened. The application is free and is not notarized by Apple.
   Click the grey button *Done*. The blue button *Move to Trash* would delete the application.
3. Open *System Settings → Privacy & Security*, scroll down to *Security* and click *Open Anyway* next to the message about SIQuester.
   The button is available for about an hour after an attempt to start the application.
4. Click *Open Anyway* in the second warning and confirm with your password or Touch ID. This is required once for every version.

If macOS stops the `.dmg` too, allow it in the same way. On macOS 14 and earlier, Control-click SIQuester and choose *Open*.
If macOS reports that the application is damaged, run `xattr -dr com.apple.quarantine /Applications/SIQuester.app` in Terminal.
macOS 12 or later is required, the application has been tested on macOS 15. The interface starts in Russian. For English, open the settings (⌘,), choose English under *Язык приложения* and restart the application.

**Building:** `bash tools/macos/build.sh` on a Mac, or `python tools/macos/package.py` on any system. See the commands above.
