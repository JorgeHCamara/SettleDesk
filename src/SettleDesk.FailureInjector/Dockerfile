# Build context is the repository root.
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/SettleDesk.Domain/SettleDesk.Domain.csproj src/SettleDesk.Domain/
COPY src/SettleDesk.Contracts/SettleDesk.Contracts.csproj src/SettleDesk.Contracts/
COPY src/SettleDesk.Application/SettleDesk.Application.csproj src/SettleDesk.Application/
COPY src/SettleDesk.Infrastructure/SettleDesk.Infrastructure.csproj src/SettleDesk.Infrastructure/
COPY src/SettleDesk.FailureInjector/SettleDesk.FailureInjector.csproj src/SettleDesk.FailureInjector/
RUN dotnet restore src/SettleDesk.FailureInjector/SettleDesk.FailureInjector.csproj

COPY src/SettleDesk.Domain/ src/SettleDesk.Domain/
COPY src/SettleDesk.Contracts/ src/SettleDesk.Contracts/
COPY src/SettleDesk.Application/ src/SettleDesk.Application/
COPY src/SettleDesk.Infrastructure/ src/SettleDesk.Infrastructure/
COPY src/SettleDesk.FailureInjector/ src/SettleDesk.FailureInjector/
COPY samples/documents/packing-list-PL-5530.pdf samples/documents/
RUN dotnet publish src/SettleDesk.FailureInjector/SettleDesk.FailureInjector.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS runtime
# curl is only used by the container healthcheck.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SettleDesk.FailureInjector.dll"]
