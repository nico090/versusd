# Cómo desplegar VersusD

Paso a paso, de cero a gente jugando. Hay cuatro piezas, y el orden importa porque cada una
necesita la anterior:

| Pieza | Qué es | Dónde corre |
|-------|--------|-------------|
| **Master server** | FastAPI + MongoDB: cuentas, lobbies, y levanta un contenedor por partida | El VPS, con Docker |
| **Servidor dedicado (DS)** | El build Linux del juego, empaquetado como imagen de Docker | El VPS: lo arranca el master |
| **Relay** | Light Reflective Mirror, para jugar sin servidor dedicado ni puertos abiertos | El VPS, con Docker |
| **Clientes** | Windows, Android y **navegador (WebGL)** | La máquina de cada jugador |

> Este documento reemplaza al viejo `DEPLOY.txt`, que quedó como historia en `docs/plans/archive/`.

---

## 0. Antes de empezar

**En tu PC (para buildear):**

- Unity **6000.0.52f1**, con los módulos *Linux Build Support (IL2CPP o Mono)*, *Linux
  Dedicated Server Build Support* y *WebGL Build Support*. Sin el módulo de Dedicated Server
  el menú del paso 2 falla.
- Docker Desktop, si querés probar todo en local antes de subirlo.

**En el VPS:**

- Linux con Docker y el plugin `docker compose`.
- Una IP pública fija. Para el juego en navegador desde un sitio `https`, además, **un dominio**
  (ver el paso 5.3).

Chequeo rápido de que el repo está sano antes de buildear nada:

```powershell
powershell -ExecutionPolicy Bypass -File Tools/check-compile.ps1
powershell -ExecutionPolicy Bypass -File Tools/check-repo.ps1
powershell -ExecutionPolicy Bypass -File Tools/run-tests.ps1
```

---

## 1. El master server

### 1.1 Secretos

En el VPS, dentro de `master-server/`:

```bash
cp .env.example .env
python3 -c "import secrets; print(secrets.token_hex(32))"   # una vez por cada secreto
```

Completá en `.env` como mínimo:

| Variable | Qué poner |
|----------|-----------|
| `SECRET_KEY` | Un hex de 64 caracteres. Firma los logins. |
| `SERVER_SHARED_SECRET` | Otro distinto. Es la clave con la que los DS le hablan al master. |
| `RELAY_AUTH_KEY` | Otro. **Tiene que coincidir** con `authenticationKey` del `LightReflectiveMirrorTransport` del cliente, o el relay rechaza a todos. |
| `VPS_PUBLIC_IP` | La dirección a la que se conectan los jugadores. Una IP, o un **dominio** si vas a usar el juego en navegador desde `https` (paso 5.3). |
| `MASTER_DOMAIN` | Solo en producción con TLS: el dominio del master, p. ej. `master.tudominio.com`. |
| `CORS_ORIGINS` | Solo si hay cliente WebGL: los orígenes desde donde se sirve, separados por coma. P. ej. `https://tujuego.netlify.app,http://localhost:8080`. Vacío = sin CORS = el navegador no puede llamar al master. |
| `GAME_SERVER_WS_CERT_DIR` | Solo para `wss` (paso 5.3). Vacío está bien para empezar. |

Con `REQUIRE_SECURE_SECRETS=true` (el default) el master **se niega a arrancar** si quedó algún
`dev-insecure-change-me`. Es a propósito.

### 1.2 Levantarlo

**Prueba o LAN, sin TLS** (API en `:8001`):

```bash
cd master-server
docker compose up -d --build
```

**Producción, con TLS** (Caddy saca el certificado de Let's Encrypt para `MASTER_DOMAIN` y
publica en 80/443; el `:8001` deja de estar expuesto):

```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
```

El DNS de `MASTER_DOMAIN` tiene que apuntar al VPS **antes** de levantarlo, o Caddy no consigue
el certificado.

### 1.3 Verificar

```bash
curl http://localhost:8001/health          # sin TLS
curl https://master.tudominio.com/health   # con TLS
docker compose logs -f master-server
```

---

## 2. El servidor dedicado

Lo que corre cada partida. El master lo arranca solo cuando alguien crea un lobby dedicado; vos
solamente tenés que dejar la imagen construida en el VPS.

### 2.1 Buildear

En Unity: **`Boss Room / Release Builds / Servidor dedicado (Linux)`**.

Deja el build en `com.unity.multiplayer.samples.coop/Builds/Server/` (con `VersusD.x86_64`
adentro). La carpeta se borra antes de cada build, así que no guardes nada ahí.

Sin abrir el Editor, por línea de comandos:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.0.52f1\Editor\Unity.exe" -batchmode -quit `
  -projectPath com.unity.multiplayer.samples.coop `
  -executeMethod VersusD.Editor.Build.ReleaseBuilds.BuildServerCommandLine `
  -logFile build-server.log
```

> El batchmode **no** corre si el proyecto ya está abierto en otro Editor.

### 2.2 Imagen de Docker

Desde la raíz del repo (en tu PC, o copiando `Builds/Server/` al VPS):

```bash
docker build -f master-server/Dockerfile.gameserver -t versused-game-server:latest \
  com.unity.multiplayer.samples.coop/Builds/Server
```

Si la construís en tu PC, llevala al VPS con:

```bash
docker save versused-game-server:latest | gzip > gs.tar.gz
# copiar gs.tar.gz al VPS, y ahí:
gunzip -c gs.tar.gz | docker load
```

### 2.3 Cambiar de versión

Los contenedores de partidas viejas siguen con la imagen vieja. Después de cargar una nueva:

```bash
docker ps --filter "name=gs-" -q | xargs -r docker rm -f
```

Eso corta las partidas en curso. **Cualquier cambio de C# del servidor necesita este paso**,
aunque no toque nada de red: el DS es un build, no lee el código del repo.

---

## 3. El relay

Ya está en `docker-compose.yml` como el servicio `relay`: se levanta junto al master en el paso
1.2. Usa **7777/udp** (tráfico) y **7776/udp** (NAT punch).

Lo usan los lobbies **sin** servidor dedicado: un jugador hace de host y los demás pasan por el
relay. El navegador **no** lo puede usar (ver 5.4).

---

## 4. Firewall del VPS

| Puerto | Protocolo | Para qué |
|--------|-----------|----------|
| `8001` | TCP | Master sin TLS. En producción, en su lugar: |
| `80`, `443` | TCP | Master con TLS (Caddy) |
| `9000-9999` | **UDP** | Un puerto por partida dedicada (KCP) |
| `19000-19999` | **TCP** | El mismo puerto + 10000, WebSocket para el navegador |
| `7777`, `7776` | **UDP** | Relay |

Que `9000-9999` sea UDP y `19000-19999` sea TCP no es un error: la PC y el celular hablan KCP
sobre UDP, el navegador no puede y habla WebSocket sobre TCP. El mismo DS escucha los dos.

---

## 5. El juego en el navegador (WebGL)

### 5.1 Cómo funciona

- El navegador no tiene UDP, así que el cliente WebGL usa **SimpleWebTransport** (WebSocket).
- El DS escucha **los dos** transportes a la vez: KCP en su puerto y WebSocket en ese puerto
  **+ 10000**. Esa suma vive en `WebSocketTransports.PortOffset` (Unity) y en
  `websocket_port_offset` (master); si cambiás una, cambiá la otra.
- En el navegador los lobbies son siempre dedicados: no se puede hostear ni usar el relay.
- La página puede decirle al juego a qué master hablar con `?master=`:
  `https://tujuego.com/?master=https://master.tudominio.com`. Si no está, usa el `baseUrl` de
  `Assets/GameData/MasterServerConfig.asset`.

### 5.2 Buildear

En Unity: **`Boss Room / Release Builds / Cliente de navegador (WebGL)`**. Deja todo en
`com.unity.multiplayer.samples.coop/Builds/WebGL/`.

El build sale comprimido con Gzip y con *decompression fallback*: funciona en cualquier hosting
estático, aunque no mande los headers `Content-Encoding`. Cambia algunos valores de
`ProjectSettings/` (plataforma WebGL); es esperable verlos en el diff.

Por línea de comandos: igual que el 2.1, con
`-executeMethod VersusD.Editor.Build.ReleaseBuilds.BuildWebGLCommandLine`.

Hay que buildearlo **contra la misma versión** de código que el DS. Un cliente y un servidor de
versiones distintas fallan al spawnear con `size mismatch`, y se lee como problema de red.

### 5.3 Servirlo

Un build WebGL no se abre con doble click: necesita un servidor web.

**A. Prueba en local o LAN, `http`** — con el compose incluido:

```bash
cd master-server
docker compose -f docker-compose.web.yml up -d
# abrir http://localhost:8080/?master=http://localhost:8001
```

Sirve `Builds/WebGL` (cambiable con `WEBGL_BUILD_DIR`). Agregá `http://localhost:8080` a
`CORS_ORIGINS` y reiniciá el master. Como la página es `http`, el juego habla `ws://` y no hace
falta ningún certificado.

**B. Producción, `https`** — subí el contenido de `Builds/WebGL/` a un hosting estático
(itch.io como *HTML5*, Netlify, Cloudflare Pages, GitHub Pages). Ahí hay tres reglas, y las tres
vienen del navegador, no del juego:

1. **El master tiene que ser `https`.** Una página `https` no puede llamar a una API `http`
   (*mixed content*). Usá el overlay de producción del 1.2 y abrí la página con
   `?master=https://master.tudominio.com`.
2. **Su origen tiene que estar en `CORS_ORIGINS`.** Exacto, con esquema y sin barra final:
   `https://tujuego.netlify.app`.
3. **El DS tiene que hablar `wss://`**, con un certificado válido para la dirección a la que se
   conectan los jugadores. Los certificados son para dominios, no para IPs, así que:
   - Apuntá un dominio al VPS, p. ej. `play.tudominio.com`, y poné **ese dominio** en
     `VPS_PUBLIC_IP`. Los clientes de PC y celular lo resuelven igual que una IP.
   - Sacá un certificado para ese dominio (p. ej. `certbot certonly --standalone -d play.tudominio.com`)
     y convertilo a `.pfx`:
     ```bash
     openssl pkcs12 -export -out /opt/versusd-certs/cert.pfx \
       -inkey /etc/letsencrypt/live/play.tudominio.com/privkey.pem \
       -in /etc/letsencrypt/live/play.tudominio.com/fullchain.pem -passout pass:
     ```
   - En la misma carpeta, un `cert.json`:
     ```json
     { "path": "/certs/cert.pfx", "password": "" }
     ```
   - En `.env`: `GAME_SERVER_WS_CERT_DIR=/opt/versusd-certs` y reiniciá el master. Cada DS
     nuevo monta esa carpeta en `/certs` y lee `WS_SSL_CERT_JSON=/certs/cert.json`.

   La ruta es **del host**, no del contenedor del master: el master le pide a Docker que monte
   esa carpeta en cada DS. Cuando el certificado se renueve (cada 90 días con Let's Encrypt),
   regenerá el `.pfx`; las partidas nuevas ya toman el nuevo.

> El overlay de producción ya ocupa el 80 y el 443 del VPS con el Caddy del master. Por eso, en
> producción, el WebGL va en un hosting aparte (B) y no en `docker-compose.web.yml`.

### 5.4 Lo que el navegador no puede

- **Hostear** una partida ni usar el **relay**: los dos necesitan UDP. Si no hay servidores
  dedicados libres, el juego lo avisa en vez de caer al relay.
- **Rendimiento**: el navegador corre más lento que la versión de PC. Elegí calidad *Low* o
  *Medium* en las opciones.

---

## 6. Clientes de PC y Android

- **Windows**: *File / Build Profiles*, plataforma Windows, Build. El cliente lee el master de
  `MasterServerConfig.asset`: cambiá su `baseUrl` (al `https://` de producción) **antes** del
  build y con el Editor abierto, desde el Inspector.
- **Android**: igual, plataforma Android. El joystick en pantalla aparece solo en táctil.

Ninguno de los dos necesita certificados ni CORS: hablan KCP por UDP directo.

---

## 7. Verificar que anda

1. `curl …/health` responde.
2. Desde un cliente, crear una cuenta y un lobby **dedicado**. En el VPS:
   ```bash
   docker ps --filter "name=gs-"          # aparece un gs-<puerto>
   docker logs -f gs-9000                 # el log del DS de esa partida
   ```
   En el log, buscar `[Web] Servidor escuchando KCP udp/… y WebSocket tcp/…` y que no haya
   excepciones al cargar la escena.
3. Un segundo cliente se une al mismo lobby. Si es WebGL, abrir la consola del navegador (F12):
   tiene que conectar a `ws://…:19000` o `wss://…:19000`.
4. Jugar una partida entera hasta la pantalla de resultados. Después, [`SMOKE.md`](SMOKE.md)
   tiene la lista completa.

---

## 8. Cuando algo falla

| Síntoma | Causa probable |
|---------|----------------|
| El master no arranca y el log habla de secretos | Quedó un `dev-insecure-change-me` en `.env`. |
| Se crea el lobby pero nadie entra | Firewall: falta `9000-9999/udp` (PC) o `19000-19999/tcp` (navegador). |
| Spawn falla con `size mismatch` | Cliente y DS de versiones distintas. Rebuild de los dos (2.1 y 2.3). |
| El cliente se desconecta solo con `Unknown message id` | No es la red: ver *Mirror limpia los handlers* en `CLAUDE.md`. |
| El navegador: `blocked by CORS policy` | Falta el origen exacto en `CORS_ORIGINS`. Reiniciá el master después de cambiarlo. |
| El navegador: `Mixed Content` | La página es `https` y el master es `http`. Usar el overlay de producción y `?master=https://…`. |
| El navegador conecta a `wss://` y falla sin decir nada | El DS no tiene certificado, o es para otro nombre. Revisar el 5.3 y el log del `gs-`. |
| La página WebGL queda en blanco | Se abrió como archivo, o el hosting no sirve `.wasm` con el tipo correcto. Usar el 5.3. |
| El relay rechaza a todos | `RELAY_AUTH_KEY` distinto del `authenticationKey` del cliente. |
| Arreglé algo del servidor y sigue igual | El DS viejo sigue corriendo: paso 2.3. |
| Con `docker-compose.prod.yml`, Caddy no consigue certificado | El DNS de `MASTER_DOMAIN` no apunta al VPS, o el 80 está bloqueado. |
