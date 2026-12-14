# Сторонние материалы

Реестр всего, что взято не у нас. Лицензию каждого пункта нужно перепроверить перед публикацией игры.

| Что | Автор | Лицензия | Где лежит | Для чего |
|---|---|---|---|---|
| Downtown City MegaKit [Standard] | Quaternius | CC0 1.0 | `BlackRussia/Assets/Resources/Downtown/` | Модули фасадов, тротуары, разметка, три готовых здания (текстуры уменьшены) |
| Universal Base Characters [Standard] | Quaternius | CC0 1.0 | `BlackRussia/Assets/Resources/People/` | Тела мужчины и женщины, причёски, брови, глаза (текстуры уменьшены) |
| Universal Animation Library [Standard] | Quaternius | CC0 1.0 | `BlackRussia/Assets/Resources/People/UAL.fbx` | Анимации: ожидание, ходьба, бег, спринт, стойка и выстрел с пистолетом |
| Cars Pack (ноябрь 2018) | Quaternius | CC0 1.0 | `BlackRussia/Assets/Resources/Cars/` | Семь машин: седан, хэтчбек, внедорожник, два спорткара, такси и полицейская (только FBX) |
| City Kit (Roads) 2.2 | Kenney | CC0 1.0 | `BlackRussia/Assets/ThirdParty/Kenney/city-kit-roads/` | Дороги, перекрёстки, мосты, развязки для большого мира (`world-plan.md`) |
| City Kit (Commercial) 2.1 | Kenney | CC0 1.0 | `BlackRussia/Assets/ThirdParty/Kenney/city-kit-commercial/` | Небоскрёбы и магазины: деловой центр, набережная |
| City Kit (Suburban) 2.0 | Kenney | CC0 1.0 | `BlackRussia/Assets/ThirdParty/Kenney/city-kit-suburban/` | Частные дома, заборы, деревья: деревни и пригороды |
| City Kit (Industrial) 2.0 | Kenney | CC0 1.0 | `BlackRussia/Assets/ThirdParty/Kenney/city-kit-industrial/` | Склады, заводы, краны: порты и промзоны |
| Car Kit 3.1 | Kenney | CC0 1.0 | `BlackRussia/Assets/ThirdParty/Kenney/car-kit/` | Низкополигональные машины (пока в игре не используются) |
| UI Pack 2.0 | Kenney | CC0 1.0 | `BlackRussia/Assets/ThirdParty/Kenney/ui-pack/` | Кнопки, панели, слайдеры и значки в пяти цветах (PNG), шрифты Kenney Future; пока в игре не используются |
| Interface Sounds 1.0 | Kenney | CC0 1.0 | `BlackRussia/Assets/ThirdParty/Kenney/interface-sounds/` | 100 звуков кнопок и интерфейса (OGG); пока в игре не используются |

Деревья, фонари, урны и гидранты, текстура листвы, шейдер людей (`Assets/Shaders/Person.shader`) написаны или сгенерированы нами. Сетки `Male_Body.asset` и `Female_Body.asset` — производные от тел Universal Base Characters (Quaternius, CC0): их утончает и сглаживает редакторский скрипт `PeopleTailor`, поэтому они тоже CC0. Одежду шейдер рисует по линиям кроя, а не по текстурам, отдельных файлов масок нет.

## Библиотеки через Package Manager

Подключены по git-ссылке с закреплённой версией (тег или коммит), перед подключением код прочитан: нет запуска процессов, сетевых вызовов из редактора и записи вне проекта. Лицензия сверена с файлом `LICENSE` в самом репозитории.

| Пакет | Автор | Лицензия | Версия | Для чего |
|---|---|---|---|---|
| UniTask (`com.cysharp.unitask`) | Cysharp | MIT | 2.5.11, коммит `2e993ff` | async/await без лишних выделений памяти: загрузка чанков, задержки, таймеры |
| NaughtyAttributes (`com.dbrizov.naughtyattributes`) | dbrizov | MIT | 2.1.6, коммит `b11d62b` (ветка upm) | Кнопки и удобные поля в инспекторе через атрибуты |
| Graphy (`com.tayx.graphy`) | Tayx (Martín Pane) | MIT | 4.0.0, коммит `1068f3d` | Счётчик FPS, памяти и звука поверх игры, в том числе на телефоне |
| In-game Debug Console (`com.yasirkula.ingamedebugconsole`) | Süleyman Yasir Kula | MIT | 1.9.1, коммит `afd8381` | Консоль с ошибками и командами внутри игры: на телефоне видно ошибки без `adb` |

Graphy и консоль подключены к игре через `DevTools.cs`: включаются только в Development-сборке и в редакторе. Префабы-варианты лежат в `Assets/Resources/DevTools/` (их пересобирает меню Black Russia ▸ Dev tools ▸ Rebuild prefabs). Ресурсы Resources попадают и в обычную сборку, поэтому перед релизом папку нужно убрать из Resources.

## Идеи из чужих репозиториев (код не копировался)

Эти репозитории написаны для серверов на Lua, Pawn и JS. Код из них в проект не попал: в Unity они не работают. Из них взяты только игровые идеи, а реализация написана с нуля на C#. Лицензия на идеи не распространяется, поэтому в таблице отмечено, что у репозитория сказано о лицензии.

| Репозиторий | Лицензия | Что взято как идея | Где реализовано у нас |
|---|---|---|---|
| xchopin/FiveM-RP-Boilerplate | не указана | Работы (таксист, дальнобойщик, сбор), зарплата, банк, голод и жажда, магазины еды | `JobSystem.cs`, `Wallet.cs` (Bank), `NeedsSystem.cs`, `CityServices.cs` |
| skyrossm/np-gangmap | WTFPL | Карта районов с цветами банд | `CityMap.cs`, `GangSystem.cs` |
| DignitySAMP/SP-RP | не указана | Банды и фракции, районы | `GangSystem.cs` |

Не использованы и не скачивались: `Riddlesonnet9830/grand-theft-auto-mod-rpocket-team` и `SpiritipGhost95397/v-rpocket-core-framework-fivem` (приманка с запуском архива «от администратора», признаки вредоноса) и `Parad1st/Black-Russia-Source` (чужой лаунчер и клиент коммерческой игры, к Unity отношения не имеет, нужные ему «файлы игры» лежат на Google Drive).

## Откуда взято

Три набора Quaternius скачаны со страниц автора на itch.io (quaternius.itch.io) бесплатным путём «No thanks, just take me to the downloads», без оплаты. Платные «Source»-версии не покупались. В папках лежат `License.txt` из архивов (`Downtown/License.txt`, `People/License_UBC.txt`, `People/License_UAL.txt`), в них указано CC0 1.0. Использовать CC0 можно в любых проектах, в том числе коммерческих. Указывать автора не обязательно, но принято: «Quaternius (quaternius.com)».

Cars Pack скачан со страницы набора на сайте автора (quaternius.com/packs/cars.html): кнопка «Download» ведёт на общую папку Google Диска, оттуда взяты семь FBX и `License.txt` (CC0 1.0), без оплаты. `License.txt` лежит в `Cars/`. Кузова и колёса приводятся к осям игры в `CarModels.cs`, краска перекрашивается по имени материала, настройки импорта задаёт `Assets/Editor/CarImport.cs`.

Наборы Kenney в первой версии (City Kit Commercial и Suburban, Car Kit, Mini Characters) мы из проекта удаляли: тогда здания собирались из модулей Quaternius, деревья и мелочь строятся кодом (`Props.cs`), машины взяты из Quaternius Cars Pack, а люди стоят на телах Quaternius. 14 декабря 2026 пять наборов Kenney (City Kit Roads, Commercial, Suburban, Industrial и Car Kit) добавлены заново как заготовка для большого мира из `world-plan.md`. Скачаны с kenney.nl бесплатным путём «Continue without donating». `License.txt` (CC0 1.0) лежит в каждой папке. В архивах модели повторены в трёх форматах; мы оставили только FBX (с папками `Textures`, превью и документацией), а копии в OBJ/MTL и GLB удалили, чтобы Unity не импортировал одно и то же дважды. Всего 263 FBX: Roads 95, Commercial 41, Suburban 40, Industrial 37, Car Kit 50. Они лежат в `Assets/ThirdParty/`, а не в `Resources/`, и пока никем не используются, поэтому в APK не попадают. Там же лежат UI Pack и Interface Sounds (скачаны так же, 14 декабря 2026): у UI Pack убрана папка `Vector/` (SVG повторяют PNG, а Unity без отдельного пакета SVG не импортирует). В шрифтах Kenney Future (UI Pack) по проверке `Font.HasCharacter` есть кириллица и знак ₽; на экране отрисовка не проверялась.

## Как добавлять новое

1. Положить файлы в `BlackRussia/Assets/Resources/<Автор>/<Набор>/` вместе с лицензией из архива.
2. Добавить строку в таблицу выше с источником и лицензией.
3. Если лицензия не CC0 и не MIT, отметить это и решить вопрос до публикации.

Пока открытые вопросы по лицензиям:
- Всё стороннее на сегодня под CC0 (Quaternius). Остальные кандидаты (контроллер машины MIT, PBR-текстуры ambientCG) ещё не подключены.
