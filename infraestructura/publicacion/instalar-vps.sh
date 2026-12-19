#!/usr/bin/env bash
set -euo pipefail
[[ $(id -u) -eq 0 ]] || { echo "Ejecutar como root en el VPS." >&2; exit 2; }
base=/opt/agromar
origen=$(cd "$(dirname "$0")" && pwd)
install -d -m 0755 "$base/bin" "$base/versiones"
install -d -m 0700 "$base/privado" "$base/privado/docker"
install -m 0755 "$origen/desplegar.sh" "$base/bin/desplegar.sh"
install -m 0755 "$origen/consultar.sh" "$base/bin/consultar.sh"
install -m 0644 "$origen/compose.demo.yml" "$base/bin/compose.demo.yml"
if [[ ! -e "$base/privado/.env" ]]; then
    umask 077
    {
        printf 'MONGO_PASSWORD=%s\n' "$(openssl rand -hex 24)"
        printf 'ADMIN_PASSWORD=%s\n' "$(openssl rand -hex 12)"
        printf 'EMPLEADO_PASSWORD=%s\n' "$(openssl rand -hex 12)"
    } > "$base/privado/.env"
    umask 022
fi
if [[ ! -d "$base/repositorio.git" ]]; then git init --bare "$base/repositorio.git"; fi
install -m 0644 "$origen/agromar-publicacion.service" /etc/systemd/system/agromar-publicacion.service
install -m 0644 "$origen/agromar-publicacion.timer" /etc/systemd/system/agromar-publicacion.timer
systemctl daemon-reload
systemctl enable --now agromar-publicacion.timer
echo "Publicación automática y configuración privada de Agromar listas."
