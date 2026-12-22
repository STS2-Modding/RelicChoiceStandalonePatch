# Unit tests of this patch: the dependency rules, and that what it reaches for still exists in the installed game.
# Nothing is installed or changed in the game. The game folder comes from STS2_PATH (or STS2_GAME).
$ErrorActionPreference = 'Stop'
dotnet run --project (Join-Path $PSScriptRoot '..\tests\Tests') -c Release
exit $LASTEXITCODE
