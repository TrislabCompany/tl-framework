---
paths:
  - "src/Tests/TestHost/Dockerfile"
  - "src/Tests/TestHost/compose.yaml"
  - "scripts/test-host.ps1"
  - "src/Tests/Integration.Tests/**"
---

# Docker

How images, containers and volumes are made, reused and cleaned on a developer's machine. Read before you build an
image, start containers or clean up Docker. Several worktrees and agents share one Docker, so whatever a task leaves
behind stays on the disk of everyone who works here. The starters (`tl-product-saas`, `tl-product-webapp`) have the
same rule for their images, their AppHost or compose project and their volumes.

## Images

- The only image the framework builds is the test host's (`src/Tests/TestHost/Dockerfile`, tag `tl-test-host:local`),
  through `scripts/test-host.ps1` or its compose file. Never pull or pin `latest`: every image has a version, and in a
  Dockerfile or compose file also a digest.
- The Dockerfile restores before it copies the code: the stage `projects` keeps only the `*.csproj`, `*.props` and
  `*.targets` files, so a change to the code reuses the restore layer, and the NuGet download cache is a BuildKit cache
  mount (`nuget-http`). Keep that shape when you change it.
- A one-off image (a smoke test, a trial build) is tagged `tl-tmp-<topic>` and removed with `docker rmi` when the task
  ends.

## Containers

- Integration tests start their own Postgres, Redis and rustfs with Testcontainers and remove them at the end (Ryuk).
  Never stop the Ryuk container, and never start the tests' infrastructure by hand.
- The test host's services run in the compose project `tl-test-host`, one copy for the main clone and every worktree:
  `scripts/test-host.ps1 -Action down` the one that runs before you start another. It also deletes the project's own
  volumes, which hold only test data.

## Cleaning up

- When a worktree is removed, also remove the `tl-tmp-*` images its tasks built.
- When Docker takes too much disk (`docker system df`), remove only what nothing uses and nothing names:

  ```sh
  docker builder prune -f --filter until=168h   # build cache older than 7 days; the cache mounts go too
  docker image prune -f                         # untagged images only
  docker volume prune -f                        # unused volumes without a name only
  ```

  Never add `--all` to `docker volume prune`, never run `docker system prune --volumes` and never
  `docker compose down -v` a starter's project unless the user asks: they delete named volumes, which hold the local
  databases of the starters. Removing a tagged image (`docker rmi`) is fine when nothing runs it; it is pulled or built
  again when needed.
