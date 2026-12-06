# The test host as an image, for the performance and security runs in CI (README.md, "Run it as a
# container"). Same shape as a product's API image (tl-product-saas): stage 1 publishes with the
# .NET SDK, stage 2 is the chiseled ASP.NET runtime with a non-root user, on port 8080. Both base
# images are pinned by digest; Renovate keeps the digests current. Never pushed, never deployed.
# The build context is the repository root:
#   docker build -f src/Tests/TestHost/Dockerfile -t tl-test-host .

# Only the files dotnet restore reads, at their paths. This stage runs on every change, but its result changes
# only when a project or props file does, so the restore layer of the build stage stays cached.
FROM mcr.microsoft.com/dotnet/sdk:11.0.100-resolute@sha256:2794448a07118a6eaf00f29ab5d2bf44928517ce5ff86505a63a69230374f599 AS projects
WORKDIR /repo
COPY src/ src/
RUN find src -type f ! -name '*.csproj' ! -name '*.props' ! -name '*.targets' -delete

FROM mcr.microsoft.com/dotnet/sdk:11.0.100-resolute@sha256:2794448a07118a6eaf00f29ab5d2bf44928517ce5ff86505a63a69230374f599 AS build
WORKDIR /repo
# Restore reads the project files and Directory.Build.props and Directory.Packages.props, which hold the
# versions; the host references every module. Then the whole of src/ but the other tests
# (Dockerfile.dockerignore) is copied. The NuGet download cache is a BuildKit cache mount: it outlives the
# layers, so a changed project file downloads only the packages that changed.
COPY global.json ./
COPY --from=projects /repo/src src/
RUN --mount=type=cache,id=nuget-http,target=/nuget-http NUGET_HTTP_CACHE_PATH=/nuget-http \
    dotnet restore src/Tests/TestHost/TestHost.csproj
COPY src/ src/
# IsPublishable is false in the project so nothing publishes it by accident; this build asks for it.
RUN dotnet publish src/Tests/TestHost/TestHost.csproj --configuration Release --no-restore \
    -p:IsPublishable=true --output /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0.0-resolute-chiseled@sha256:045ba65412b8edcc2f70a779163bf4353d450f72535a0dddf6188d6d945bfaef
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "Trislab.TestHost.dll"]
