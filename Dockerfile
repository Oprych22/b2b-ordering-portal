# One image serves every client deployment; clients differ only in configuration.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
# Not called VERSION: MSBuild reads environment variables as properties.
ARG APP_VERSION=dev
WORKDIR /src
COPY LoveB2B.slnx ./
COPY src/LoveB2B.Domain/LoveB2B.Domain.csproj src/LoveB2B.Domain/
COPY src/LoveB2B.Infrastructure/LoveB2B.Infrastructure.csproj src/LoveB2B.Infrastructure/
COPY src/LoveB2B.Web/LoveB2B.Web.csproj src/LoveB2B.Web/
RUN dotnet restore src/LoveB2B.Web/LoveB2B.Web.csproj
COPY src/ src/
RUN dotnet publish src/LoveB2B.Web/LoveB2B.Web.csproj -c Release -o /app --no-restore \
    -p:InformationalVersion=$APP_VERSION -p:IncludeSourceRevisionInInformationalVersion=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
# Owned by the app user so a fresh named volume mounted here is writable.
RUN mkdir /keys && chown app:app /keys
ENV ASPNETCORE_URLS=http://+:8080 \
    DataProtection__KeysPath=/keys
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "LoveB2B.Web.dll"]
