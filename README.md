# JarWin-Atoll

Стартовый WPF-каркас JarWin, созданный с нуля по результатам изучения инфраструктуры Atoll.
Это не копия Atoll и не перенос его функций.

## Требования
- Windows 10/11
- Visual Studio 2026 или .NET 10 SDK
- Workload/компонент разработки классических приложений .NET

## Запуск
Откройте `JarWin.Atoll.sln` в Visual Studio и запустите проект `JarWin.Atoll`.
Либо из корня репозитория:

```powershell
dotnet run --project .\src\JarWin.Atoll\JarWin.Atoll.csproj
```

## Что уже заложено
- WPF / C# / .NET 10
- borderless transparent desktop window
- отдельная оболочка окна и поверхность интерфейса
- компактное и раскрытое состояния
- базовая spring-анимация размера и положения
- общие цвета и стили в ResourceDictionary
- разделение Core, Animation, Controls, Themes и Views

## Техническая основа Atoll
- оригинальные RubberStack, Spring, GlassEffect и ChromaticEffect;
- Magnification API с отдельным STA-потоком и GDI fallback;
- выделенный Frost capture worker с тремя буферами, подавлением одинаковых кадров и адаптивной частотой;
- два переиспользуемых WriteableBitmap слоя с cross-fade;
- HLSL-преломление жидкого стекла и CPU fallback;
- курсорная деформация формы и пружинные переходы.

Это адаптация технических компонентов Atoll, а не полная копия приложения. Отличия и неперенесённые части
перечислены в [документации переноса](docs/ORIGINAL-ATOLL-PORTING.md).

## Пока намеренно отсутствуют
Музыка, погода, VPN, JARVIS, OCR, таймер, виджеты и другие продуктовые функции.
Они будут добавляться отдельно в рамках JarWin.
