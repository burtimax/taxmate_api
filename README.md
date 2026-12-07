# TaxMate Report Parser API

Бэкенд для парсинга брокерских отчётов, расчёта налоговой базы и выгрузки Excel / декларации.

## Архитектура (модульный монолит)

См. [docs/ARCHITECTURE_MODULES.md](../docs/ARCHITECTURE_MODULES.md).

| Проект | Роль |
|--------|------|
| `src/TaxMate.Api` | Host (FastEndpoints, DI, миграции) |
| `src/BuildingBlocks/*` | Shared, Core, TaxKit |
| `src/Modules/Platform` | Клиенты, FX, каталог, Identity |
| `src/Modules/UltimaBcs` | Отчёт ultima-bcs |
| `src/Modules/_Template` | Шаблон нового отчёта + HOWTO |

**Новый отчёт:** копируй [`src/Modules/_Template/README.md`](src/Modules/_Template/README.md).

## Запуск

```bash
cd src/TaxMate.Api
dotnet run
```

API: `http://localhost:5080`  
Swagger: `http://localhost:5080/swagger`

## Endpoints

- `POST /api/reports/ultima-bcs/parse` — загрузка PDF
- `POST /api/reports/ultima-bcs/recalculate` — пересчёт с ручными расходами
- `POST /api/reports/ultima-bcs/export` — Excel-пояснение
- `GET /api/reports` — каталог отчётов
- `GET /api/health`
