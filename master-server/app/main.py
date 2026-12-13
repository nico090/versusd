from contextlib import asynccontextmanager

from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware

from .config import settings
from .database import init_db
from .routers import auth, lobby, profile, servers, stats
from .security import assert_secrets_configured


@asynccontextmanager
async def lifespan(_app: FastAPI):
    # Abort early if JWT / server secrets still hold insecure defaults.
    assert_secrets_configured()
    init_db()
    yield


app = FastAPI(
    title="BossRoom Master Server",
    description="Auth, lobby browser and player stats for the PvP deathmatch.",
    version="0.1.0",
    lifespan=lifespan,
)

# The WebGL build calls this API from the page's origin, so the browser needs CORS.
# Native clients and game servers don't care. Off unless CORS_ORIGINS is set.
if settings.cors_origin_list():
    app.add_middleware(
        CORSMiddleware,
        allow_origins=settings.cors_origin_list(),
        allow_credentials=False,
        allow_methods=["*"],
        allow_headers=["*"],
    )

app.include_router(auth.router)
app.include_router(lobby.router)
app.include_router(servers.router)
app.include_router(stats.router)
app.include_router(profile.router)


@app.get("/health", tags=["meta"])
def health():
    return {"status": "ok"}
