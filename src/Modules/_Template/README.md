# Шаблон модуля отчёта (`_Template`)

HOWTO: как добавить новый тип отчёта в TaxMateParser, скопировав этот шаблон.

> Шаблон **не регистрируется в Host** и **не входит в solution**. Он лежит в репозитории только как заготовка для копирования.
> Живой пример полностью реализованного модуля — [`src/Modules/UltimaBcs/`](../UltimaBcs/).

## 1. Когда использовать

Создавайте новый модуль из шаблона, когда появляется **новый тип отчёта** со своим форматом файла, своими правилами парсинга и/или расчёта и собственными таблицами:

- новый брокер или новый формат выписки (PDF, XLSX, XML);
- новый налоговый или технологический (нетаксовый) отчёт;
- отчёту нужна собственная схема БД и собственные HTTP-маршруты.

Не создавайте модуль, если нужно лишь расширить существующий отчёт (новое поле, новая строка в расчёте) — правьте существующий модуль.

## 2. Rename map

При копировании замените все вхождения:

| Что в шаблоне | На что заменить | Пример (`{Name}` = `Freedom`) | Где встречается |
|---|---|---|---|
| `_Template` | `{Name}` (PascalCase) | `TaxMate.Modules.Freedom` | папка модуля, имена проектов, namespace, `RootNamespace` |
| `SampleReport` | `{Name}` (PascalCase) | `FreedomDocument`, `FreedomModule`, `IFreedomParser`, `FreedomService` | классы, файлы, `AddSampleReportModule` → `Add{Name}Module` (замена буквальная: `SampleReportParser` → `{Name}Parser`) |
| `SampleDbContext` | `{Name}DbContext` | `FreedomDbContext` | `Infrastructure/Persistence` |
| `sample-report` | url slug (kebab-case) | `freedom` | `ReportTypeIds`, `Prefix` группы endpoint'ов, теги Swagger, маршрут фронтенда |
| `sample_report` | PG-схема (snake_case) | `freedom` | `SampleDbContext.Schema`, `CREATE SCHEMA`, миграции |
| `ReportTypeId` | значение = slug | `"freedom"` | `ReportTypeIds.{Name}`, поле `ReportTypeId` в `IReportModule` и в каталоге отчётов |

Правила:

- `ReportTypeId` **равен** url slug и не меняется после первого релиза — он записан в каталоге отчётов (`ReportCatalog`).
- Схема PG уникальна для модуля и не пересекается со схемами других модулей и Platform.
- После копирования выполните поиск по `_Template`, `SampleReport`, `sample-report`, `sample_report`, `Sample` — не должно остаться вхождений.

## 3. Шаги

### 3.1. Copy

Скопируйте папку `src/Modules/_Template/` в `src/Modules/{Name}/`:

```powershell
Copy-Item -Recurse src/Modules/_Template src/Modules/{Name}
```

### 3.2. Rename

1. Переименуйте папки и `.csproj`:
   - `TaxMate.Modules._Template` → `TaxMate.Modules.{Name}`
   - `TaxMate.Modules._Template.Tests` → `TaxMate.Modules.{Name}.Tests`
2. Переименуйте файлы `SampleReport*.cs`, `SampleDbContext.cs`.
3. Выполните замену по таблице из раздела 2 (namespace, классы, константы, строки slug/схемы).
4. Обновите `ProjectReference` в тестовом проекте на новый `.csproj`.
5. `README.md` в скопированной папке удалите или замените описанием конкретного модуля.

### 3.3. Solution

```powershell
dotnet sln TaxMateParser.sln add src/Modules/{Name}/TaxMate.Modules.{Name}/TaxMate.Modules.{Name}.csproj
dotnet sln TaxMateParser.sln add src/Modules/{Name}/TaxMate.Modules.{Name}.Tests/TaxMate.Modules.{Name}.Tests.csproj
```

Команды выполняются в `ReportParserApi/`. Папка `_Template` в solution **не добавляется**.

### 3.4. Implement

Реализуйте заглушки (везде есть `TODO`):

1. `Domain/{Name}Document.cs` — доменная модель отчёта.
2. `Application/I{Name}Parser.cs` и `Infrastructure/{Name}Parser.cs` — `CanParse` и `Parse` (сейчас `CanParse` возвращает `false`, `Parse` бросает `NotImplementedException`).
3. `Application/{Name}Service.cs` — оркестрация: parse → сохранение в схему модуля → `IReportCatalogWriter.UpsertAsync`. Клиента ищите через `IClientStore.FindByIdentifierAsync` (без автосоздания).
4. `Infrastructure/Persistence/*` — сущности (наследуют `ModuleBaseEntity`), `{Name}DbContext`.
5. `Endpoints/*` — рабочие endpoint'ы (parse, load, export и т.д.) внутри группы `api/reports/{slug}`.

### 3.5. Migration

1. Добавьте `IDesignTimeDbContextFactory<{Name}DbContext>` (образец — `UltimaBcsDbContextFactory` в `UltimaBcs`).
2. Создайте начальную миграцию:

   ```powershell
   dotnet ef migrations add Init{Name} `
     --project src/Modules/{Name}/TaxMate.Modules.{Name} `
     --context {Name}DbContext `
     --output-dir Infrastructure/Persistence/Migrations
   ```

3. Реализуйте `MigrateAsync` в модуле (сейчас — пустая заглушка с `TODO`):

   ```csharp
   await using var scope = services.CreateAsyncScope();
   var db = scope.ServiceProvider.GetRequiredService<{Name}DbContext>();
   await db.Database.ExecuteSqlRawAsync("CREATE SCHEMA IF NOT EXISTS " + {Name}DbContext.Schema, ct);
   await db.Database.MigrateAsync(ct);
   ```

   Таблица истории миграций (`__EFMigrationsHistory`) лежит в схеме модуля, поэтому схема создаётся до `MigrateAsync`. `EnsureCreated` не используйте.

### 3.6. Host: `Add{Name}Module`

Шаблон в Host **не подключён**. Для нового модуля подключите его в Host (`Program.cs`):

```csharp
builder.Services.Add{Name}Module(builder.Configuration);

// FastEndpoints должен видеть сборку модуля:
builder.Services.AddFastEndpoints(o =>
{
    o.Assemblies = [ /* ... существующие ... */ typeof({Name}Module).Assembly ];
});

// При старте приложения — применить миграции всех модулей:
foreach (var module in app.Services.GetServices<IReportModule>())
    await module.MigrateAsync(app.Services);
```

В Host также должны быть зарегистрированы платформенные реализации `IClientStore` и `IReportCatalogWriter` (Platform). Сам модуль на Platform не ссылается — только на контракты `TaxMate.Core`.

### 3.7. Frontend

В `FrontendParser/src/`:

1. `features/{slug}/` — страница и компоненты отчёта (образец — `features/ultima-bcs/`).
2. `app/App.tsx` — `<Route path="/reports/{slug}" element={<{Name}Page />} />`.
3. `app/layout/AppLayout.tsx` — пункт меню (`id: '{slug}'`, `path: '/reports/{slug}'`).
4. `shared/api/client.ts` — функции вызова `${API_BASE}/api/reports/{slug}/...`.
5. `features/clients/ClientsPage.tsx` — ссылка «Открыть» для отчётов с `reportTypeId === '{slug}'`.

### 3.8. Tests

В `TaxMate.Modules.{Name}.Tests`:

- `Parsing/` — тесты парсера на фикстурах (минимум: `CanParse` для валидного и невалидного файла, `Parse` валидного отчёта);
- `Application/` — тесты сервиса (оркестрация, вызов `IReportCatalogWriter`);
- для налоговых отчётов — тесты калькулятора и правил;
- минимальные тесты шаблона (`CanParse_WhenCalled_ReturnsFalse`, создание сервиса) замените реальными.

Запуск:

```powershell
dotnet test src/Modules/{Name}/TaxMate.Modules.{Name}.Tests
```

## 4. Правила изоляции

Модуль — вертикальный срез; он не знает о других модулях.

- **Никаких ссылок на другие модули** (`UltimaBcs`, другие `Modules/*`) и на `Platform` — ни `ProjectReference`, ни `using`. Допустимы только `TaxMate.Core`, `TaxMate.Shared` (и `TaxMate.TaxKit` для налоговых отчётов).
- **`ClientId` — это `Guid` без FK.** В схеме модуля нет внешних ключей на таблицы Platform и других модулей; навигаций на клиентов и пользователей в сущностях нет. Аудит — только `Guid?` ссылки (`CreatedById`, `UpdatedById`, `DeletedById`).
- **Клиенты** — только через `IClientStore` (`TaxMate.Core.Abstractions`).
- **Каталог отчётов** — запись только через `IReportCatalogWriter` (`UpsertAsync`, `SoftDeleteByModuleReportAsync`). Прямых обращений к таблицам каталога нет.
- **Собственная схема PG** (`{schema}`), собственный `DbContext`, собственная история миграций в этой же схеме. Таблицы других схем не читаются и не изменяются.
- **Собственный URL-префикс** `api/reports/{slug}` — задаётся в `Group` модуля целиком, без вложения в группы Platform.
- Мягкое удаление через `DeletedAt` + глобальный query filter.
- Данные между модулями не передаются; если нужна общая функциональность — выносите в `BuildingBlocks` (`Core`/`Shared`), а не в другой модуль.

## 5. Налоговый vs технологический

| | Налоговый отчёт | Технологический отчёт |
|---|---|---|
| Пример | Ultima / BCS (расчёт налоговой базы, декларация) | импорт/нормализация данных без налоговых расчётов |
| `TaxMate.TaxKit` | **подключается** | **не подключается** |
| Что даёт TaxKit | экспортёры (пояснение к декларации, декларация), налоговые расчёты | — |

Шаблон по умолчанию **не ссылается на TaxKit**. Для налогового отчёта:

1. В `.csproj` модуля раскомментируйте/добавьте:

   ```xml
   <ProjectReference Include="..\..\..\BuildingBlocks\TaxMate.TaxKit\TaxMate.TaxKit.csproj" />
   ```

2. В `{Name}Module.AddServices` зарегистрируйте нужные сервисы TaxKit (по образцу `UltimaBcsModule.cs`: `IExplanationExcelExporter`, `IDeclarationDeExporter` через `TryAddSingleton`).
3. Налоговые правила и калькулятор держите в `Application/Tax/` модуля; общие переиспользуемые части — в TaxKit.

Технологический отчёт TaxKit не использует: любые налоговые типы в нём — признак неверной границы модуля.

## 6. Чеклист PR

- [ ] Нет вхождений `_Template`, `SampleReport`, `sample-report`, `sample_report` в новом модуле.
- [ ] `ReportTypeId` = url slug; константа в `Domain/ReportTypeIds.cs`; значение уникально среди модулей.
- [ ] Нет ссылок на Platform и другие модули (проверить `.csproj` и `using`).
- [ ] TaxKit подключён **только** для налоговых отчётов.
- [ ] `ClientId` — `Guid?` без FK; в схеме модуля нет внешних ключей на чужие схемы.
- [ ] Запись в каталог идёт через `IReportCatalogWriter`; клиент — через `IClientStore`.
- [ ] Собственная схема PG, миграция `Init{Name}` создана и применяется через `MigrateAsync`.
- [ ] Префикс endpoint'ов `api/reports/{slug}`; маршруты доступны в Swagger с тегом `{slug}`.
- [ ] Модуль добавлен в `TaxMateParser.sln` и подключён в Host (`Add{Name}Module`, миграции при старте).
- [ ] Frontend: страница, route, пункт меню, API-клиент.
- [ ] Тесты парсера и сервиса; `dotnet build` и `dotnet test` проходят.
- [ ] Папка `_Template` не изменена и не подключена в Host/solution.
- [ ] Документация обновлена ([`docs/ARCHITECTURE_MODULES.md`](../../../../../docs/ARCHITECTURE_MODULES.md), если добавлены публичные маршруты).

## 7. Ссылки

- Архитектура модулей: [`docs/ARCHITECTURE_MODULES.md`](../../../../../docs/ARCHITECTURE_MODULES.md)
- Живой пример полноценного модуля (налоговый отчёт): `src/Modules/UltimaBcs/` — [`../UltimaBcs/`](../UltimaBcs/)
  - модуль и DI: `TaxMate.Modules.UltimaBcs/UltimaBcsModule.cs`
  - endpoint'ы: `TaxMate.Modules.UltimaBcs/Endpoints/`
  - персистентность и миграции: `TaxMate.Modules.UltimaBcs/Infrastructure/Persistence/`
  - тесты: `TaxMate.Modules.UltimaBcs.Tests/`
- Контракты платформы: `src/BuildingBlocks/TaxMate.Core/` (`IReportModule`, `IClientStore`, `IReportCatalogWriter`)
