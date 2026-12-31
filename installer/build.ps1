# Đóng gói app Windows thành artifacts\SyncMobile-Setup-<phiên bản>.exe, đã kèm .NET và Windows App SDK.
param([string]$Work = "$env:TEMP\SyncMobile-publish")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) { throw 'Chưa cài Inno Setup 6.' }
if ((Test-Path $Work) -and (Get-ChildItem $Work)) { throw "Thư mục tạm $Work đang có file. Hãy dọn hoặc truyền -Work khác." }

dotnet publish "$root\SyncMobile\SyncMobile.csproj" -c Release -f net11.0-windows10.0.19041.0 -p:RuntimeIdentifierOverride=win-x64 -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -o $Work -v q
if ($LASTEXITCODE) { throw 'Publish lỗi.' }
$icon = Get-ChildItem "$root\SyncMobile\obj\Release" -Recurse -Filter *.ico | Select-Object -First 1
& $iscc /Qp "/DSourceDir=$Work" "/DIconFile=$($icon.FullName)" "$PSScriptRoot\SyncMobile.iss"
if ($LASTEXITCODE) { throw 'Đóng gói lỗi.' }
Get-ChildItem "$root\artifacts\*.exe" | Select-Object FullName, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
