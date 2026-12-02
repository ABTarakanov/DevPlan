# Ежедневный бэкап DevPlan: pg_dump -Fc из контейнера PostgreSQL с ротацией.
# Пример запуска: .\tools\backup\backup.ps1 -OutDir D:\Backups\DevPlan -KeepDays 30
param(
    [string]$Container = 'devplan-postgres-1',
    [string]$Database = 'devplan',
    [string]$User = 'devplan',
    [string]$OutDir = (Join-Path (Get-Location) 'backups'),
    [int]$KeepDays = 30
)

$ErrorActionPreference = 'Stop'
$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$file = "devplan-$stamp.dump"
$remote = "/tmp/$file"

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

try {
    docker exec $Container pg_dump -U $User -d $Database -Fc -f $remote
    if ($LASTEXITCODE -ne 0) { throw "pg_dump завершился с кодом $LASTEXITCODE" }

    docker cp "${Container}:${remote}" (Join-Path $OutDir $file)
    if ($LASTEXITCODE -ne 0) { throw "docker cp завершился с кодом $LASTEXITCODE" }
}
finally {
    docker exec $Container rm -f $remote 2>$null | Out-Null
}

$cutoff = (Get-Date).AddDays(-$KeepDays)
Get-ChildItem -Path $OutDir -Filter 'devplan-*.dump' |
    Where-Object { $_.LastWriteTime -lt $cutoff } |
    Remove-Item -Force

$size = (Get-Item (Join-Path $OutDir $file)).Length
Write-Output ("Бэкап: {0} ({1:N1} МБ), хранение {2} дн." -f (Join-Path $OutDir $file), ($size / 1MB), $KeepDays)
