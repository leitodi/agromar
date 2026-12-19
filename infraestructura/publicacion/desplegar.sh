#!/usr/bin/env bash
set -euo pipefail

base=/opt/agromar
repo="$base/repositorio.git"
version="${1:-}"
[[ $# -eq 1 && "$version" =~ ^[a-f0-9]{40}$ ]] || { echo "Commit inválido." >&2; exit 2; }
exec 9>"$base/publicacion.lock"
flock 9

if [[ -L "$base/actual" && "$(basename "$(readlink -f "$base/actual")")" == "$version" ]] &&
    curl --fail --silent --max-time 5 http://127.0.0.1:4310/api/salud >/dev/null; then
    exit 0
fi

git --git-dir="$repo" fetch --no-tags --depth=1 https://github.com/leitodi/agromar.git refs/heads/testing
verificado=$(git --git-dir="$repo" rev-parse FETCH_HEAD)
if [[ "$version" != "$verificado" ]]; then
    echo "El commit de testing fue reemplazado por otro más reciente."
    exit 0
fi

ruta="$base/versiones/$version"
if [[ ! -d "$ruta" ]]; then
    temporal=$(mktemp -d "$base/versiones/.preparacion.XXXXXXXX")
    git --git-dir="$repo" archive "$version" | tar -xf - -C "$temporal"
    mv -- "$temporal" "$ruta"
fi

compose() {
    local release=$1
    shift
    AGROMAR_VERSION="$release" AGROMAR_RUTA="$base/versiones/$release" docker compose --project-name agromar-demo \
        --env-file "$base/privado/.env" \
        -f "$base/bin/compose.demo.yml" "$@"
}

anterior=
if [[ -L "$base/actual" ]]; then anterior=$(basename "$(readlink -f "$base/actual")"); fi
compose "$version" build
if compose "$version" up -d --no-build --wait --wait-timeout 180 &&
    curl --fail --silent --show-error --max-time 10 http://127.0.0.1:4310/api/salud >/dev/null; then
    ln -sfn "$ruta" "$base/actual"
    echo "Agromar publicado: $version"
else
    if [[ "$anterior" =~ ^[a-f0-9]{40}$ && "$anterior" != "$version" ]]; then
        echo "Restaurando versión anterior $anterior" >&2
        compose "$anterior" up -d --no-build --wait --wait-timeout 180
    fi
    exit 1
fi
