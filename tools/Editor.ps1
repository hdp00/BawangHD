. "$PSScriptRoot/Env.ps1"
dotnet build src/BawangHD.Game/BawangHD.Game.csproj -m:1
Confirm-ExitCode 'Compile'
& $Editor --editor --language en --path src/BawangHD.Game
