# Перенос оригинального Atoll в JarWin.Atoll

## Источники

- Оригинал: https://github.com/Fuwni/dynamic-island-windows
- Оригинальная ветка: `main`
- Зафиксированный исходный commit: `012560b3b2138b3d2dfb605e864063204cbe8e4e`
- Целевой репозиторий: https://github.com/JarWin-on/JarWin.Atoll
- Целевая ветка: `master`

## Полный исходный порт

Коммит `93eaa5a1d2f8b37686254b96ab25b451eefee819` переносит 170 файлов оригинального приложения (около 2.89 MB) в `src/JarWin.Atoll`.

Перенесены:
- оригинальные `App.xaml`, `App.xaml.cs`, `Program.cs`, `GlobalUsings.cs`;
- `MainWindow.xaml`, `MainWindow.xaml.cs` и все partial-файлы главного окна;
- все оригинальные файлы `Services/`;
- все оригинальные файлы `Views/`, включая `RubberStack`, `GlassEffect`, `ChromaticEffect`, `CharacterView`, `SeasonView` и другие визуальные компоненты;
- исходные ресурсы, иконка, языковые JSON и темы;
- оригинальные `Settings`, `Native`, `MagCapture`, `CaptureService`, `Spring` и `SpringEase`.

Для всех 170 выбранных файлов SHA целевых blob совпадает с исходным SHA, кроме проектного файла, который намеренно адаптирован. Таким образом, исходники XAML/C# и ресурсы не пересоздавались и не переписывались.

### Адаптация проектной идентичности

`DynamicIsland.csproj` перенесён как `JarWin.Atoll.csproj`. Для приложения установлены:
- `AssemblyName`: `JarWin`;
- `Product`: `JarWin`;
- `AssemblyTitle`: `JarWin`.

`RootNamespace` (`DynamicIsland`) сохранён, поскольку XAML, code-behind и типы оригинала связаны этим namespace. Версия приложения установлена в `1.0.0`. Updater переведён с `Fuwni/dynamic-island-windows` на `JarWin-on/JarWin.Atoll`; если релизы JarWin ещё не опубликованы, приложение не показывает ложное обновление.

## Что намеренно не переносилось

Не копировались документация upstream, маркетинговые скриншоты, установщики и packaging, исходные CI workflows, вспомогательные promo/i18n tools. Целевой репозиторий сохраняет собственные README, документацию, solution и GitHub Actions workflow.

## Важные последствия

Этот перенос намеренно включает полный набор оригинальных модулей Atoll, в том числе продуктовые функции. Они оставлены как часть исходного каркаса, чтобы владелец проекта мог после запуска решить, какие разделы и возможности сохранить, удалить или связать с JarWin.

Не утверждается, что проект уже собирается или запускается. Необходимы:
1. успешный Windows GitHub Actions build;
2. локальная проверка в Visual Studio на Windows;
3. ручная проверка стекла, Magnification/GDI, анимаций, DPI, нескольких мониторов и поведения окна.

## Лицензия

Оригинальный файл MIT License сохранён в `src/JarWin.Atoll/LICENSE`. Дополнительное сводное уведомление находится в корне репозитория: `THIRD_PARTY_NOTICES.md`.
