# Checklist de humo

Se corre al cerrar cada fase de refactor y antes de cada deploy. No es una suite exhaustiva:
cada punto cubre **una regresión que este proyecto ya tuvo al menos una vez**, así que un
tilde acá vale más que un test genérico.

Los pasos 5 a 9 solo se pueden verificar contra un **servidor dedicado headless**, no en P2P
host. Esa es justamente la trampa: casi todos estos bugs funcionaban bien en host y estaban
rotos en DS. Si solo probás como host, no probaste nada.

---

## Antes de empezar

- [ ] `pwsh Tools/check-repo.ps1` sale en 0
- [ ] `pwsh Tools/check-compile.ps1` sale en 0
- [ ] Unity abre el proyecto sin errores rojos en consola

Si cambió C# del servidor, además:

```
docker build -f master-server/Dockerfile.gameserver -t versused-game-server:latest com.unity.multiplayer.samples.coop/Builds
docker rm -f gs-9000     # tira el DS viejo para que el master respawnee la imagen nueva
```

> Sin el `docker rm -f`, el master reusa el contenedor viejo y vas a estar probando el
> build anterior. Ya pasó: se perdió un ciclo entero de build y test por esto.

---

## Flujo básico

| # | Paso | Qué se rompe si falla |
|---|------|----------------------|
| 1 | Startup carga y pasa a MainMenu sin quedarse colgado | Bootstrap / escena inicial |
| 2 | Crear sala P2P, entrar a CharSelect, elegir héroe, marcar Ready, entrar a la arena | Flujo de sesión completo |
| 3 | Un segundo cliente se une por código y aparece en CharSelect | Matchmaking / master server |
| 4 | La UI arranca con el restyle aplicado (basalto + neón), no con el skin de BossRoom | Los sistemas que se auto-instalan en runtime |

---

## Servidor dedicado — lo que solo falla acá

| # | Paso | Regresión que cubre |
|---|------|--------------------|
| 5 | El cliente ve **moverse** a los otros personajes y a los proyectiles | NetworkTransform vestigial de NGO: el server mueve pero no replica |
| 6 | Al atacar se ve la **animación de swing** en el otro cliente, no solo el daño | NetworkAnimator server-driven no llega a clientes en headless |
| 7 | Al morir, el que mató **suma punto** y el muerto **respawnea** | Hooks de SyncVar no corren en un DS puro |
| 8 | La pose de muerte / faint se ve en los demás clientes | Misma causa que el 7, vía life-state |
| 9 | El mapa carga entero para un cliente remoto, no solo para el host | Cargas aditivas no se replican solas en Mirror |

---

## Reconexión

| # | Paso | Regresión que cubre |
|---|------|--------------------|
| 10 | Salir de una partida y **entrar a otra sin cerrar el juego**: muertes y entradas siguen registrándose | `NetworkClient.Shutdown()` limpia los handlers; la segunda conexión quedaba muda y el cliente se desconectaba solo |
| 11 | Si el host se va, los demás ven el aviso y la tabla final | Cierre de sala |

---

## Bots

| # | Paso |
|---|------|
| 12 | Agregar bots a una sala: aparecen, se mueven, atacan y puntúan |

---

## Móvil

| # | Paso | Nota |
|---|------|------|
| 13 | El joystick en pantalla aparece y mueve al personaje | En el Editor necesita **Device Simulator** para verse |
| 14 | El apuntado táctil y el zoom responden | |
| 15 | La pantalla de PostGame responde al toque | Tuvo un bug de input legacy |

---

## Diagnóstico si algo falla

`F3` en PC o **tres dedos** en móvil abre el panel de red: rtt, jitter, buffer y las últimas
líneas de log. Antes de culpar al relay, mirá si aparece `Unknown message id` — eso es el
paso 10, no un problema de red.
