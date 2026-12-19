# Publicación de la demo Agromar

La rama testing se verifica mediante GitHub Actions y el VPS consulta automáticamente los resultados satisfactorios cada tres minutos. La rama main se compila y queda disponible como referencia estable. Los scripts de publicación se instalan en `/opt/agromar/bin` con un temporizador de systemd. La base MongoDB, las claves de Data Protection y las contraseñas de demostración son independientes.

El servicio web publica exclusivamente en `127.0.0.1:4310`; el proxy Nginx del VPS sirve HTTPS con el dominio de Agromar. MongoDB queda en una red Docker privada con autenticación. La configuración privada debe estar en `/opt/agromar/privado/.env`, con permisos restringidos. Las variables obligatorias de ese archivo son MONGO_PASSWORD, ADMIN_PASSWORD y EMPLEADO_PASSWORD. Deben ser valores aleatorios independientes y conservarse entre despliegues. No guardar ese archivo en Git.

GitHub Actions solo necesita acceso de lectura al repositorio. El VPS lee los resultados públicos del workflow; no se crean claves SSH para GitHub ni reglas sudoers. Para instalar el servicio, copiar los scripts, unidades systemd y compose.demo.yml a una carpeta de preparación en el VPS y ejecutar instalar-vps.sh como administrador. El Compose instalado pertenece al servidor; las modificaciones de infraestructura requieren actualizarlo explícitamente.

El servicio verifica el commit contra la punta de testing, construye los contenedores, espera el estado saludable y conserva la versión anterior para restaurarla si falla el arranque. Las imágenes se etiquetan por commit y el volumen de MongoDB se conserva. La demo usa exclusivamente cuentas ficticias y contraseñas privadas de demostración. Los accesos rápidos solo aparecen en desarrollo local.
