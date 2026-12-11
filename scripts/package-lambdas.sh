#!/bin/sh
# Builds the four Lambda packages Terraform deploys into artifacts/lambda/:
#   api.zip (also used by the migrate function), extract.zip, match.zip, reconcile.zip
# Framework-dependent publish for the managed dotnet10 runtime on x86_64.
# Needs the .NET SDK from global.json; `make package-lambdas-docker` runs it in the pinned SDK image.
set -eu

root="$(cd "$(dirname "$0")/.." && pwd)"
out="${1:-$root/artifacts/lambda}"
mkdir -p "$out"

package() {
  # package <project folder> <zip name>
  dotnet msbuild "$root/src/$1/$1.csproj" -restore \
    -t:PackageLambda -p:Configuration=Release -p:RuntimeIdentifier=linux-x64 -p:SelfContained=false \
    -p:LambdaPackagePath="$out/$2.zip" -v:quiet -nologo
  echo "packaged $out/$2.zip ($(wc -c < "$out/$2.zip") bytes)"
}

package SettleDesk.Api api
package SettleDesk.Workers.Extract extract
package SettleDesk.Workers.Match match
package SettleDesk.Workers.Reconcile reconcile
