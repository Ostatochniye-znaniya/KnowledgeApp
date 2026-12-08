# Деплой backend

Деплой KnowledgeApp — это сборка образа и **атомарное переключение** контейнера
`api`. База и MinIO при обычном деплое не перезапускаются.

```
GitHub Actions
  └─ deploy.tar.gz ──scp──▶ /tmp/deploy.tar.gz
                              │
                              ▼
                    deploy.sh deploy
                      1. распаковка в .deploy/staging.*   (живой стек не тронут)
                      2. docker build ──▶ knowledgeapp-api:<sha>
                      3. publish compose + .env
                      4. compose up --no-build --wait     (пересоздаётся только api)
                      5. verify: running + healthy
                         ├─ ok      → state.env, prune старых образов
                         └─ ошибка  → откат на предыдущий образ
```

## Что изменилось в алгоритме

| | Было | Стало |
| --- | --- | --- |
| Сборка | `COPY ./ ./` → NuGet-кэш инвалидировался на каждом коммите | сначала только `.csproj`, слой `restore` переиспользуется |
| Контекст сборки | весь репозиторий, включая `.git`, `bin/obj`, бекапы БД | `.dockerignore`, только нужные файлы |
| Переключение | `compose down` → `up --build --force-recreate` | `up --no-build --wait`, образ собран заранее |
| `db` / `minio` | пересоздавались на каждом деплое (`--force-recreate`) | не трогаются вообще |
| Простой | всё время сборки (десятки секунд — минуты) | только замена контейнера `api` (~1–3 с) |
| Проверка готовности | фиксированный `sleep 15` | `healthcheck` + `up --wait` |
| Ошибка сборки | каталог уже очищен → стек сломан | стек не меняется, деплой просто падает |
| Откат | не реализован (input `action: rollback` ни на что не влиял) | `./deploy.sh rollback`, образ и конфиг предыдущего деплоя |
| Диск сервера | образы копились | `image prune` + хранение последних `KEEP_IMAGES` версий |

## Команды

```bash
./deploy.sh              # деплой (deploy)
./deploy.sh rollback     # откат на предыдущий образ + конфиг
./deploy.sh status       # состояние стека, сети и образов
./deploy.sh --help       # справка
```

### Ручной деплой на сервере

```bash
cd /home/oz-admin/csh/backend
git pull                     # или распаковать новый пакет
DEPLOY_COMPOSE_FILE=docker-compose.yml ./deploy.sh deploy
```

Скрипт можно запускать и из распакованного пакета в `/tmp`, указав каталог
проекта:

```bash
DEPLOY_ROOT=/home/oz-admin/csh/backend \
DEPLOY_SOURCE_DIR=/tmp/deploy-package \
DEPLOY_COMPOSE_FILE=docker-compose.yml \
APP_IMAGE=knowledgeapp-api:manual-1 \
  /tmp/deploy-package/deploy.sh deploy
```

### Откат

```bash
cd /home/oz-admin/csh/backend
./deploy.sh rollback
```

Через Actions: **Actions → Deploy backend → Run workflow → action: rollback**.
Откатывается и образ, и `docker-compose.yml`/`.env` предыдущего деплоя.

## Переменные окружения

| Переменная | По умолчанию | Назначение |
| --- | --- | --- |
| `DEPLOY_ROOT` | каталог скрипта | каталог проекта на сервере |
| `DEPLOY_SOURCE_DIR` | — | уже распакованные исходники |
| `DEPLOY_PACKAGE` | — | путь к `deploy.tar.gz` |
| `DEPLOY_COMPOSE_FILE` | `docker-compose.dev.yml` | compose-файл |
| `APP_IMAGE` | `knowledgeapp-api:<sha>` | тег образа |
| `GIT_SHA` | `git rev-parse` | ревизия для метки образа |
| `NETWORK_NAME` | из compose | внешняя docker-сеть |
| `HEALTH_TIMEOUT` | `180` | ожидание готовности, секунды |
| `KEEP_IMAGES` | `5` | сколько версий образа хранить |
| `BUILD_CONTEXT` | `.` | контекст сборки |
| `BUILD_DOCKERFILE` | `Deploy/Dockerfile` | Dockerfile |
| `BUILD_PULL` | `false` | обновлять базовые образы при сборке |
| `REBUILD` | `false` | собирать даже если тег уже есть |

Состояние деплоя лежит в `.deploy/`:

```
.deploy/
├── state.env        # APP_IMAGE, GIT_SHA, DEPLOYED_AT, COMPOSE_FILE, NETWORK_NAME
├── previous/        # образ и конфиги предыдущего деплоя (для rollback)
├── deploy.lock      # защита от параллельных деплоев (flock)
└── staging.*/       # временные исходники (удаляются при успехе)
```

## Требования

* Docker 20.10+ (BuildKit), Docker Compose v2 (рекомендуется 2.17+ для `--wait`).
* На сервере не нужны .NET SDK и Node: всё собирается в контейнере.
* `curl` внутри runtime-образа — используется healthcheck'ом.

Если `compose up --wait` недоступен, скрипт автоматически переходит на
ручное ожидание healthcheck'а (опрос `docker inspect`), поэтому старый
`docker-compose` v1 тоже работает.

## Диагностика

```bash
./deploy.sh status                                   # что запущено и на какой версии
docker compose -f docker-compose.yml -p knowledgeapp-prod ps
docker logs -f knowledgeapp-api-dev
curl -fsS http://127.0.0.1:8000/health               # healthcheck API
```

`/health` — новый эндпоинт (`KnowledgeApp.API/Program.cs`), отдаёт `200` и
`{"status":"ok"}`. Он намеренно не ходит в БД: деплой не должен ждать MySQL,
чтобы понять, что API поднялся.

## Что осталось за рамками

* Сборка в CI с публикацией в registry (сейчас сборка идёт на сервере,
  но с кэшем слоёв).
* Blue-green переключение (сейчас — пересоздание одного контейнера,
  простой ~1–3 с).
* Автоматический бэкап БД перед миграциями: миграции выполняются при старте
  API, поэтому перед рискованным релизом стоит сделать дамп вручную
  (`DbBackups/`).
