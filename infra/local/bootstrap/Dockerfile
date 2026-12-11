# One-shot bootstrap image: the AWS CLI, the bootstrap script and the packaged Lambdas.
# Build context is the repository root.
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS package
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/SettleDesk.Domain/SettleDesk.Domain.csproj src/SettleDesk.Domain/
COPY src/SettleDesk.Contracts/SettleDesk.Contracts.csproj src/SettleDesk.Contracts/
COPY src/SettleDesk.Application/SettleDesk.Application.csproj src/SettleDesk.Application/
COPY src/SettleDesk.Infrastructure/SettleDesk.Infrastructure.csproj src/SettleDesk.Infrastructure/
COPY src/SettleDesk.Workers.Extract/SettleDesk.Workers.Extract.csproj src/SettleDesk.Workers.Extract/
COPY src/SettleDesk.Workers.Match/SettleDesk.Workers.Match.csproj src/SettleDesk.Workers.Match/
COPY src/SettleDesk.Workers.Reconcile/SettleDesk.Workers.Reconcile.csproj src/SettleDesk.Workers.Reconcile/
RUN dotnet restore src/SettleDesk.Workers.Extract/SettleDesk.Workers.Extract.csproj -r linux-x64 \
 && dotnet restore src/SettleDesk.Workers.Match/SettleDesk.Workers.Match.csproj -r linux-x64 \
 && dotnet restore src/SettleDesk.Workers.Reconcile/SettleDesk.Workers.Reconcile.csproj -r linux-x64

COPY src/SettleDesk.Domain/ src/SettleDesk.Domain/
COPY src/SettleDesk.Contracts/ src/SettleDesk.Contracts/
COPY src/SettleDesk.Application/ src/SettleDesk.Application/
COPY src/SettleDesk.Infrastructure/ src/SettleDesk.Infrastructure/
COPY src/SettleDesk.Workers.Extract/ src/SettleDesk.Workers.Extract/
COPY src/SettleDesk.Workers.Match/ src/SettleDesk.Workers.Match/
COPY src/SettleDesk.Workers.Reconcile/ src/SettleDesk.Workers.Reconcile/
# Framework-dependent publish for the managed dotnet10 runtime (x86_64), zipped by the project's PackageLambda target.
RUN dotnet msbuild src/SettleDesk.Workers.Extract/SettleDesk.Workers.Extract.csproj \
      -t:PackageLambda -p:Configuration=Release -p:RuntimeIdentifier=linux-x64 -p:SelfContained=false \
      -p:LambdaPackagePath=/out/extract.zip \
 && dotnet msbuild src/SettleDesk.Workers.Match/SettleDesk.Workers.Match.csproj \
      -t:PackageLambda -p:Configuration=Release -p:RuntimeIdentifier=linux-x64 -p:SelfContained=false \
      -p:LambdaPackagePath=/out/match.zip \
 && dotnet msbuild src/SettleDesk.Workers.Reconcile/SettleDesk.Workers.Reconcile.csproj \
      -t:PackageLambda -p:Configuration=Release -p:RuntimeIdentifier=linux-x64 -p:SelfContained=false \
      -p:LambdaPackagePath=/out/reconcile.zip

FROM amazon/aws-cli:2.43.5
COPY --from=package /out/ /lambda/
COPY infra/local/bootstrap/bootstrap.sh /bootstrap/bootstrap.sh
# The same definition Terraform deploys; bootstrap fills in the function ARN.
COPY infra/statemachine/reconcile.asl.json /bootstrap/reconcile.asl.json
ENTRYPOINT ["/bin/sh", "/bootstrap/bootstrap.sh"]
