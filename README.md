# JarWin

JarWin — WPF-приложение для Windows 11 на .NET 10. Основной интерфейс — компактный интерактивный остров в верхней части экрана.

## Возможности

- Музыка и управление воспроизведением.
- Виджеты рабочего стола и организатор.
- Жидкое стекло, темы и анимированные персонажи.
- Чат и интеграция с веб-сервисами.
- Настройки, системная информация и инструменты Windows.

## Сборка

Требуется Windows и .NET 10 SDK. Откройте `JarWin.sln` в Visual Studio либо выполните:

```powershell
dotnet restore .\JarWin.sln
dotnet build .\JarWin.sln --configuration Release
dotnet test .\tests\DynamicIsland.Tests\DynamicIsland.Tests.csproj --configuration Release
```

Тесты Core находятся в `tests/DynamicIsland.Tests`. GitHub Actions проверяет сборки Debug/Release и запускает этот набор тестов.

## Лицензия

Сведения о стороннем коде и обязательных уведомлениях приведены в [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
