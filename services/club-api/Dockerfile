# club-api image: multi-stage, non-root, port 8080. Build from services/club-api:
#   docker build --build-arg SOURCE_REVISION=$(git rev-parse HEAD) -t club-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG SOURCE_REVISION=
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/ClubLibertador.Api/ClubLibertador.Api.csproj src/ClubLibertador.Api/
RUN dotnet restore src/ClubLibertador.Api/ClubLibertador.Api.csproj
COPY src/ src/
RUN dotnet publish src/ClubLibertador.Api/ClubLibertador.Api.csproj -c Release -o /app --no-restore \
    -p:SourceRevisionId="${SOURCE_REVISION}"
# The local settings (substitutes on, the demo password) must never reach the image; fail the build if they do.
RUN test ! -e /app/appsettings.Development.json

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "ClubLibertador.Api.dll"]
