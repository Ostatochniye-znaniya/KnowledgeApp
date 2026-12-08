#!/usr/bin/env bash
# =============================================================================
#  KnowledgeApp (backend) — деплой
# =============================================================================
#  Алгоритм (build → gate → switch):
#
#    1. Исходники готовятся в изолированной директории (.deploy/staging.*):
#       CI присылает tar-пакет, при ручном запуске используется текущий git-
#       чекаут. Работающий стек на этом этапе не затрагивается вообще.
#    2. Образ api собирается с использованием слоистого кэша Docker.
#       Если сборка упала — на сервере ничего не меняется (старая версия жива).
#    3. Только после успешной сборки обновляются compose-файл и .env,
#       затем выполняется `compose up --no-build --wait`: пересоздаётся
#       ТОЛЬКО контейнер api, база и MinIO продолжают работать.
#    4. `--wait` ждёт healthcheck контейнера (а не фиксированный sleep),
#       после чего стек проверяется ещё раз по факту (running + healthy).
#    5. Состояние (образ, ревизия, время) пишется в .deploy/state.env,
#       предыдущий образ и конфиги — в .deploy/previous/ для отката.
#    6. Старые образы и мусор вычищаются, чтобы не забивать диск сервера.
#
#  Команды:
#     ./deploy.sh              деплой (синоним: deploy)
#     ./deploy.sh rollback     откат на предыдущий образ и конфиг
#     ./deploy.sh status       состояние стека, сети и образов
#     ./deploy.sh --help       эта справка
#
#  Переменные окружения (все опциональны):
#     DEPLOY_ROOT            каталог проекта на сервере (по умолчанию — каталог скрипта)
#     DEPLOY_SOURCE_DIR      уже распакованные исходники (режим CI)
#     DEPLOY_PACKAGE         путь к deploy.tar.gz (альтернатива DEPLOY_SOURCE_DIR)
#     DEPLOY_COMPOSE_FILE    compose-файл (по умолчанию docker-compose.dev.yml)
#     APP_IMAGE              тег собираемого/запускаемого образа
#     GIT_SHA                ревизия для тега и меток образа
#     NETWORK_NAME           внешняя docker-сеть (иначе берётся из compose)
#     HEALTH_TIMEOUT         сколько секунд ждать готовности (по умолчанию 180)
#     KEEP_IMAGES            сколько прошлых образов хранить (по умолчанию 5)
#     BUILD_CONTEXT          контекст сборки (по умолчанию .)
#     BUILD_DOCKERFILE       Dockerfile (по умолчанию Deploy/Dockerfile)
#     BUILD_PULL=true        обновить базовые образы перед сборкой
#     REBUILD=true           собрать образ даже если тег уже существует
#     NO_COLOR=1             отключить цвета
# =============================================================================
set -Eeuo pipefail

# DEPLOY_ROOT — каталог проекта на сервере (скрипт может запускаться из
# распакованного пакета в /tmp, тогда ROOT задаётся снаружи).
ROOT="${DEPLOY_ROOT:-$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)}"
mkdir -p "$ROOT"
cd "$ROOT"

# --- параметры ---------------------------------------------------------------
STATE_DIR="$ROOT/.deploy"
STATE_FILE="$STATE_DIR/state.env"
PREV_DIR="$STATE_DIR/previous"
LOCK_FILE="$STATE_DIR/deploy.lock"

COMPOSE_FILE="${DEPLOY_COMPOSE_FILE:-}"
APP_IMAGE="${APP_IMAGE:-}"
BUILD_CONTEXT="${BUILD_CONTEXT:-.}"
BUILD_DOCKERFILE="${BUILD_DOCKERFILE:-Deploy/Dockerfile}"
BUILD_PULL="${BUILD_PULL:-false}"
HEALTH_TIMEOUT="${HEALTH_TIMEOUT:-180}"
KEEP_IMAGES="${KEEP_IMAGES:-5}"
DEPLOY_PACKAGE="${DEPLOY_PACKAGE:-}"
GIT_SHA="${GIT_SHA:-$(git rev-parse --short HEAD 2>/dev/null || true)}"
# Сервис приложения в compose (его образ переключается при деплое).
APP_SERVICE="${APP_SERVICE:-api}"

SRC="$ROOT"
STAGING=""
COMPOSE_CMD=()
PROJECT_NAME=""
NETWORK_NAME="${NETWORK_NAME:-}"

if [ -t 1 ] && [ -z "${NO_COLOR:-}" ]; then
    RED=$'\033[0;31m'
    GREEN=$'\033[0;32m'
    YELLOW=$'\033[1;33m'
    BLUE=$'\033[0;34m'
    NC=$'\033[0m'
else
    RED='' GREEN='' YELLOW='' BLUE='' NC=''
fi

log()   { printf '%s[%s]%s %s\n' "$BLUE" "$(date +%H:%M:%S)" "$NC" "$*"; }
info()  { log "$*"; }
ok()    { printf '%s[ OK ]%s %s\n' "$GREEN" "$NC" "$*"; }
warn()  { printf '%s[WARN]%s %s\n' "$YELLOW" "$NC" "$*" >&2; }
error() { printf '%s[FAIL]%s %s\n' "$RED" "$NC" "$*" >&2; }
die()   { error "$*"; exit 1; }

# --- очистка ---------------------------------------------------------------
cleanup() {
    local rc=$?
    if [ -n "$STAGING" ] && [ -d "$STAGING" ]; then
        if [ "$rc" -eq 0 ] || [ "${KEEP_STAGING:-false}" = "true" ]; then
            rm -rf "$STAGING"
        else
            warn "Исходники неудачной сборки сохранены: $STAGING"
        fi
    fi
    return 0
}
trap cleanup EXIT

usage() {
    awk 'NR > 1 { if ($0 ~ /^set -Eeuo/) exit; sub(/^# ?/, ""); print }' "${BASH_SOURCE[0]}"
}

# --- утилиты ---------------------------------------------------------------
require_docker() {
    command -v docker >/dev/null 2>&1 || die "Docker не установлен"
    docker info >/dev/null 2>&1 || die "Docker-демон не запущен или недоступен текущему пользователю"
    ok "Docker: $(docker --version | cut -d, -f1)"
}

detect_compose_cmd() {
    if docker compose version >/dev/null 2>&1; then
        COMPOSE_CMD=(docker compose)
        ok "Compose: plugin (docker compose)"
    elif command -v docker-compose >/dev/null 2>&1; then
        COMPOSE_CMD=(docker-compose)
        ok "Compose: standalone (docker-compose)"
    else
        die "Docker Compose не найден (нужен docker compose v2 или docker-compose v1)"
    fi
}

compose_up_help() {
    "${COMPOSE_CMD[@]}" up --help 2>/dev/null || true
}

compose_supports_wait() {
    case "$(compose_up_help)" in
        *--wait*) return 0 ;;
        *) return 1 ;;
    esac
}

compose_supports_wait_timeout() {
    case "$(compose_up_help)" in
        *--wait-timeout*) return 0 ;;
        *) return 1 ;;
    esac
}

take_lock() {
    mkdir -p "$STATE_DIR"
    if command -v flock >/dev/null 2>&1; then
        exec 9>"$LOCK_FILE"
        if ! flock -n 9; then
            die "Другой деплой уже выполняется (lock: $LOCK_FILE)"
        fi
        ok "Блокировка деплоя получена"
    else
        warn "flock недоступен — параллельные деплои не защищены"
    fi
}

# --- выбор источников и конфигурации ---------------------------------------
prepare_source() {
    if [ -n "${DEPLOY_SOURCE_DIR:-}" ]; then
        [ -d "$DEPLOY_SOURCE_DIR" ] || die "Каталог с исходниками не найден: $DEPLOY_SOURCE_DIR"
        SRC="$DEPLOY_SOURCE_DIR"
        ok "Исходники: $SRC"
    elif [ -n "$DEPLOY_PACKAGE" ]; then
        [ -f "$DEPLOY_PACKAGE" ] || die "Пакет не найден: $DEPLOY_PACKAGE"
        STAGING="$STATE_DIR/staging.$$"
        mkdir -p "$STAGING"
        log "Распаковка пакета $DEPLOY_PACKAGE"
        tar -xzf "$DEPLOY_PACKAGE" -C "$STAGING" || die "Не удалось распаковать пакет"
        if [ ! -f "$STAGING/deploy.sh" ]; then
            warn "В пакете нет deploy.sh — будет использована текущая версия скрипта"
        fi
        SRC="$STAGING"
        ok "Исходники подготовлены: $STAGING"
    else
        SRC="$ROOT"
        info "Ручной деплой из текущей директории: $ROOT"
    fi
}

detect_compose_file() {
    if [ -n "$COMPOSE_FILE" ]; then
        [ -f "$SRC/$COMPOSE_FILE" ] || die "Compose-файл не найден: $COMPOSE_FILE"
    elif [ -f "$SRC/docker-compose.dev.yml" ]; then
        COMPOSE_FILE="docker-compose.dev.yml"
        warn "DEPLOY_COMPOSE_FILE не задан — используется $COMPOSE_FILE"
    elif [ -f "$SRC/docker-compose.yml" ]; then
        COMPOSE_FILE="docker-compose.yml"
    else
        die "Не найден docker-compose.yml или docker-compose.dev.yml"
    fi
    info "Compose-файл: $COMPOSE_FILE"
}

detect_project_name() {
    if [ -n "${COMPOSE_PROJECT_NAME:-}" ]; then
        PROJECT_NAME="$COMPOSE_PROJECT_NAME"
        info "Compose-проект: $PROJECT_NAME (из COMPOSE_PROJECT_NAME)"
        return
    fi

    local from_file=""
    from_file="$(awk '/^name:[[:space:]]*/{sub(/^name:[[:space:]]*/, ""); print; exit}' "$SRC/$COMPOSE_FILE" 2>/dev/null | tr -d "\"'\r")"
    PROJECT_NAME="${from_file:-$(basename "$ROOT")}"
    info "Compose-проект: $PROJECT_NAME"
}

detect_network() {
    local raw="" default=""

    raw="$(awk '
        /^networks:/ { in_net = 1; next }
        in_net && /^[^[:space:]]/ { in_net = 0 }
        in_net && /^[[:space:]]+name:/ { sub(/^[[:space:]]+name:[[:space:]]*/, ""); print; exit }
    ' "$SRC/$COMPOSE_FILE" 2>/dev/null | tr -d "\"'\r")"

    default="$(printf '%s' "$raw" | sed -n 's/.*:-\([^}]*\)}.*/\1/p')"

    if [ -z "$NETWORK_NAME" ]; then
        if printf '%s' "$raw" | grep -q '\${'; then
            NETWORK_NAME="${default:-app-network}"
        else
            NETWORK_NAME="${raw:-app-network}"
        fi
    fi
    info "Docker-сеть: $NETWORK_NAME"
}

ensure_network() {
    if docker network inspect "$NETWORK_NAME" >/dev/null 2>&1; then
        ok "Сеть $NETWORK_NAME уже существует"
        return 0
    fi
    log "Создание сети $NETWORK_NAME"
    docker network create "$NETWORK_NAME" --driver bridge >/dev/null \
        || die "Не удалось создать сеть $NETWORK_NAME"
    docker network inspect "$NETWORK_NAME" >/dev/null 2>&1 \
        || die "Сеть $NETWORK_NAME создана, но недоступна"
    ok "Сеть $NETWORK_NAME создана"
}

resolve_image() {
    if [ -z "$APP_IMAGE" ]; then
        local tag="${GIT_SHA:-$(date +%Y%m%d-%H%M%S)}"
        APP_IMAGE="knowledgeapp-api:$tag"
    fi
    info "Образ: $APP_IMAGE"
}

validate_compose() {
    log "Проверка compose-конфигурации"
    ( cd "$SRC" && APP_IMAGE="$APP_IMAGE" NETWORK_NAME="$NETWORK_NAME" \
        "${COMPOSE_CMD[@]}" -f "$SRC/$COMPOSE_FILE" -p "$PROJECT_NAME" config -q ) \
        || die "Compose-конфигурация невалидна (проверьте .env и compose-файл)"
    ok "Конфигурация валидна"
}

# --- сборка ----------------------------------------------------------------
build_image() {
    if [ "${REBUILD:-false}" != "true" ] && docker image inspect "$APP_IMAGE" >/dev/null 2>&1; then
        ok "Образ $APP_IMAGE уже собран — сборка пропущена"
        return 0
    fi

    local started=$SECONDS
    log "Сборка $APP_IMAGE (контекст: $BUILD_CONTEXT, Dockerfile: $BUILD_DOCKERFILE)"
    local args=(
        --file "$SRC/$BUILD_DOCKERFILE"
        --tag "$APP_IMAGE"
        --label "org.opencontainers.image.revision=${GIT_SHA:-unknown}"
        --label "org.opencontainers.image.created=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
    )
    if [ "$BUILD_PULL" = "true" ]; then
        args+=(--pull)
    fi

    DOCKER_BUILDKIT=1 docker build "${args[@]}" "$SRC/$BUILD_CONTEXT" \
        || die "Сборка образа не удалась — работающий стек не изменён"

    ok "Образ собран за $((SECONDS - started)) c"
}

# --- переключение ----------------------------------------------------------
save_previous() {
    mkdir -p "$PREV_DIR"
    : > "$PREV_DIR/image"

    if [ -f "$STATE_FILE" ]; then
        cp -f "$STATE_FILE" "$PREV_DIR/state.env"
    fi

    local f
    for f in "$COMPOSE_FILE" nginx.conf .env; do
        if [ -f "$ROOT/$f" ]; then
            cp -f "$ROOT/$f" "$PREV_DIR/$(basename "$f")"
        fi
    done

    if [ -f "$ROOT/$COMPOSE_FILE" ]; then
        # Именно сервис приложения, а не первый попавшийся контейнер проекта:
        # иначе можно сохранить образ db/minio и «откатиться» на него.
        local cid=""
        cid="$("${COMPOSE_CMD[@]}" -f "$ROOT/$COMPOSE_FILE" -p "$PROJECT_NAME" ps -q "$APP_SERVICE" 2>/dev/null | awk 'NR==1')"
        if [ -n "$cid" ]; then
            docker inspect -f '{{.Config.Image}}' "$cid" 2>/dev/null > "$PREV_DIR/image" || true
        fi
    fi

    # Если контейнер ещё не запущен — берём образ последнего успешного деплоя.
    if [ ! -s "$PREV_DIR/image" ] && [ -f "$STATE_FILE" ]; then
        local from_state=""
        from_state="$(grep -m1 '^APP_IMAGE=' "$STATE_FILE" 2>/dev/null | cut -d= -f2- || true)"
        if [ -n "$from_state" ]; then
            printf '%s' "$from_state" > "$PREV_DIR/image"
        fi
    fi

    date -Iseconds > "$PREV_DIR/at" 2>/dev/null || date > "$PREV_DIR/at"
    if [ -s "$PREV_DIR/image" ]; then
        info "Предыдущий образ: $(cat "$PREV_DIR/image")"
    else
        info "Предыдущий образ: нет (первый деплой)"
    fi
}

publish_config() {
    if [ "$SRC" = "$ROOT" ]; then
        return 0
    fi
    log "Публикация конфигурации в $ROOT"

    local f dst tmp
    for f in "$COMPOSE_FILE" nginx.conf .env deploy.sh; do
        [ -f "$SRC/$f" ] || continue
        dst="$ROOT/$f"
        tmp="$STATE_DIR/.publish.$$.$RANDOM"
        cp -f "$SRC/$f" "$tmp"
        if [ "$f" = "deploy.sh" ]; then
            chmod 755 "$tmp"
        fi
        mv -f "$tmp" "$dst"
        info "обновлён $f"
    done
}

up_stack() {
    local image="${1:-$APP_IMAGE}"
    local extra=()

    if compose_supports_wait; then
        extra+=(--wait)
        if compose_supports_wait_timeout; then
            extra+=(--wait-timeout "$HEALTH_TIMEOUT")
        fi
    fi

    APP_IMAGE="$image" NETWORK_NAME="$NETWORK_NAME" "${COMPOSE_CMD[@]}" -f "$COMPOSE_FILE" -p "$PROJECT_NAME" \
        up -d --no-build --remove-orphans "${extra[@]}"
}

wait_healthy() {
    local deadline=$((SECONDS + HEALTH_TIMEOUT))
    while [ "$SECONDS" -lt "$deadline" ]; do
        if verify_stack >/dev/null 2>&1; then
            return 0
        fi
        sleep 2
    done
    return 1
}

verify_stack() {
    local total=0 bad=0 cid status health
    for cid in $("${COMPOSE_CMD[@]}" -f "$COMPOSE_FILE" -p "$PROJECT_NAME" ps -q 2>/dev/null); do
        total=$((total + 1))
        status="$(docker inspect -f '{{.State.Status}}' "$cid" 2>/dev/null || echo unknown)"
        health="$(docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{end}}' "$cid" 2>/dev/null || true)"

        if [ "$status" != "running" ]; then
            error "контейнер ${cid:0:12} в состоянии '$status'"
            bad=$((bad + 1))
        fi
        if [ -n "$health" ] && [ "$health" != "healthy" ]; then
            error "контейнер ${cid:0:12}: health=$health"
            bad=$((bad + 1))
        fi
    done

    if [ "$total" -eq 0 ]; then
        error "не найдено ни одного запущенного контейнера проекта $PROJECT_NAME"
        return 1
    fi
    [ "$bad" -eq 0 ]
}

switch_stack() {
    local started=$SECONDS
    log "Переключение на $APP_IMAGE"

    if compose_supports_wait; then
        info "ожидание healthcheck (таймаут ${HEALTH_TIMEOUT} c)"
        up_stack "$APP_IMAGE" || return 1
    else
        warn "compose без --wait — ожидание healthcheck выполняется вручную"
        up_stack "$APP_IMAGE" || return 1
        wait_healthy || return 1
    fi

    ok "Стек переключён за $((SECONDS - started)) c"
    return 0
}

write_state() {
    {
        echo "APP_IMAGE=$APP_IMAGE"
        echo "GIT_SHA=$GIT_SHA"
        echo "DEPLOYED_AT=$(date -Iseconds 2>/dev/null || date)"
        echo "COMPOSE_FILE=$COMPOSE_FILE"
        echo "NETWORK_NAME=$NETWORK_NAME"
        echo "PROJECT_NAME=$PROJECT_NAME"
    } > "$STATE_FILE"
}

print_state() {
    [ -f "$STATE_FILE" ] || return 0
    info "Текущий деплой:"
    sed 's/^/    /' "$STATE_FILE"
}

prune_images() {
    log "Очистка неиспользуемых образов"
    docker image prune -f >/dev/null 2>&1 || true

    local repo="${APP_IMAGE%:*}"
    local keep_tag="$APP_IMAGE"
    local prev_image=""
    prev_image="$(cat "$PREV_DIR/image" 2>/dev/null || true)"

    docker images "$repo" --format '{{.Tag}} {{.CreatedAt}}' 2>/dev/null \
        | sort -k2,3 -r \
        | awk -v keep="$KEEP_IMAGES" 'NR > keep { print $1 }' \
        | while read -r tag; do
            case "$tag" in
                "" | "<none>") continue ;;
            esac
            if [ "$repo:$tag" = "$keep_tag" ]; then
                continue
            fi
            if [ -n "$prev_image" ] && [ "$repo:$tag" = "$prev_image" ]; then
                continue
            fi
            docker rmi "$repo:$tag" >/dev/null 2>&1 || true
        done
    ok "Старые образы удалены (хранится до $KEEP_IMAGES тегов)"
}

# --- откат -----------------------------------------------------------------
load_prev_value() {
    local key="$1" f value=""
    for f in "$PREV_DIR/state.env" "$STATE_FILE"; do
        [ -f "$f" ] || continue
        value="$(grep -m1 "^${key}=" "$f" 2>/dev/null | cut -d= -f2- || true)"
        if [ -n "$value" ]; then
            printf '%s' "$value"
            return 0
        fi
    done
    return 1
}

restore_previous_files() {
    local f
    for f in "$PREV_DIR"/docker-compose.yml "$PREV_DIR"/docker-compose.dev.yml; do
        [ -f "$f" ] || continue
        cp -f "$f" "$ROOT/$(basename "$f")"
        COMPOSE_FILE="$(basename "$f")"
    done
    if [ -f "$PREV_DIR/nginx.conf" ]; then
        cp -f "$PREV_DIR/nginx.conf" "$ROOT/nginx.conf"
    fi
    if [ -f "$PREV_DIR/.env" ]; then
        cp -f "$PREV_DIR/.env" "$ROOT/.env"
    fi
}

do_rollback() {
    local prev_image=""
    prev_image="$(cat "$PREV_DIR/image" 2>/dev/null || true)"
    [ -n "$prev_image" ] || return 1

    if ! docker image inspect "$prev_image" >/dev/null 2>&1; then
        error "Предыдущий образ $prev_image уже удалён — откат невозможен"
        return 1
    fi

    restore_previous_files

    log "Откат на образ $prev_image"
    if ! up_stack "$prev_image"; then
        error "Не удалось поднять предыдущий образ"
        return 1
    fi

    if ! verify_stack; then
        return 1
    fi

    APP_IMAGE="$prev_image"
    ok "Стек возвращён на $prev_image"
    return 0
}

# --- команды ---------------------------------------------------------------
cmd_deploy() {
    local started=$SECONDS
    log "=== Деплой backend ==="

    require_docker
    detect_compose_cmd
    take_lock
    prepare_source
    detect_compose_file
    detect_project_name
    detect_network
    ensure_network
    resolve_image
    validate_compose

    build_image
    save_previous
    publish_config

    if ! switch_stack; then
        error "Переключение не удалось"
        if do_rollback; then
            die "Деплой отменён, стек восстановлен на предыдущей версии"
        fi
        die "Деплой не удался, откат также не удался — требуется ручной разбор"
    fi

    if ! verify_stack; then
        error "Проверка стека не пройдена"
        if do_rollback; then
            die "Деплой отменён, стек восстановлен на предыдущей версии"
        fi
        die "Стек нездоров, откат не удался — требуется ручной разбор"
    fi

    write_state
    prune_images

    echo ""
    ok "Деплой завершён за $((SECONDS - started)) c"
    print_state
    echo ""
    info "Полезные команды:"
    echo "    ${COMPOSE_CMD[*]} -f $COMPOSE_FILE ps       # статус"
    echo "    ${COMPOSE_CMD[*]} -f $COMPOSE_FILE logs -f  # логи"
    echo "    ./deploy.sh rollback                        # откат"
}

cmd_rollback() {
    log "=== Откат backend ==="
    require_docker
    detect_compose_cmd
    take_lock

    [ -d "$PREV_DIR" ] || die "Нет сохранённого предыдущего состояния ($PREV_DIR)"

    COMPOSE_FILE="${DEPLOY_COMPOSE_FILE:-docker-compose.yml}"
    [ -f "$ROOT/$COMPOSE_FILE" ] || COMPOSE_FILE="docker-compose.yml"

    restore_previous_files

    # Имя сети и ревизия берутся из состояния: в compose оно может быть
    # записано как ${NETWORK_NAME:-...}, и без этого откат ушёл бы в сеть
    # по умолчанию.
    if [ -z "$NETWORK_NAME" ]; then
        NETWORK_NAME="$(load_prev_value NETWORK_NAME || true)"
    fi
    if [ -z "$GIT_SHA" ]; then
        GIT_SHA="$(load_prev_value GIT_SHA || true)"
    fi

    if [ -f "$ROOT/$COMPOSE_FILE" ]; then
        detect_project_name
        detect_network
    else
        warn "Не найден compose-файл ни в проекте, ни в сохранённом состоянии"
        PROJECT_NAME="${COMPOSE_PROJECT_NAME:-$(basename "$ROOT")}"
        NETWORK_NAME="${NETWORK_NAME:-app-network}"
    fi

    if ! do_rollback; then
        die "Откат не удался"
    fi
    write_state
}

cmd_status() {
    require_docker
    detect_compose_cmd
    detect_compose_file
    detect_project_name
    detect_network

    echo ""
    print_state
    echo ""
    info "Контейнеры проекта $PROJECT_NAME:"
    "${COMPOSE_CMD[@]}" -f "$COMPOSE_FILE" -p "$PROJECT_NAME" ps 2>/dev/null || warn "стек не найден"
    echo ""
    info "Образы KnowledgeApp:"
    docker images 'knowledgeapp-*' --format 'table {{.Repository}}\t{{.Tag}}\t{{.Size}}\t{{.CreatedSince}}' 2>/dev/null || true
    echo ""
    info "Сеть $NETWORK_NAME:"
    docker network inspect "$NETWORK_NAME" --format '{{range .Containers}}{{.Name}} {{.IPv4Address}}{{"\n"}}{{end}}' 2>/dev/null || warn "сеть не найдена"
}

main() {
    case "${1:-deploy}" in
        deploy)   cmd_deploy ;;
        rollback) cmd_rollback ;;
        status)   cmd_status ;;
        -h|--help|help) usage ;;
        *)        die "Неизвестная команда: $1 (доступны: deploy, rollback, status)" ;;
    esac
}

main "$@"
