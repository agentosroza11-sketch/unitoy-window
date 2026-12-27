param(
    [string]$ExternalLocation = "c:\Users\agent\Desktop\Unitoy\src\Unitoy.App\bin\x64\Debug\net10.0-windows10.0.19041.0"
)

$ErrorActionPreference = "Stop"
$root = "c:\Users\agent\Desktop\Unitoy"
$extSrc = "$root\src\Unitoy.ShellExtension"
$sdkBin = "C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64"
$stageDir = "$extSrc\stage"
$msixPath = "$ExternalLocation\Unitoy.ShellExtension.msix"
$dllOut = "$ExternalLocation\Unitoy.ShellExtension.dll"

New-Item -ItemType Directory -Force -Path $ExternalLocation | Out-Null
New-Item -ItemType Directory -Force -Path "$stageDir\Assets" | Out-Null

# 1. Compile native x64 COM IExplorerCommand DLL with clang++
& clang++ -shared -O2 -std=c++17 `
    "$extSrc\UnitoyShellExtension.cpp" `
    "$extSrc\UnitoyShellExtension.def" `
    -o $dllOut `
    -lole32 -lshell32 -lshlwapi -luuid -static-libgcc -static-libstdc++
if ($LASTEXITCODE -ne 0) { throw "clang++ failed to compile Unitoy.ShellExtension.dll" }
Write-Host "Compiled $dllOut"

# 2. Stage Sparse Package MSIX files
Copy-Item "$extSrc\AppxManifest.xml" "$stageDir\AppxManifest.xml" -Force
Copy-Item "$root\src\Unitoy.App\Assets\Unitoy.png" "$stageDir\Assets\Unitoy.png" -Force

# 3. Pack Sparse MSIX
& "$sdkBin\makeappx.exe" pack /d $stageDir /p $msixPath /o /nv
if ($LASTEXITCODE -ne 0) { throw "makeappx failed" }
Write-Host "Packed $msixPath"

# 4. Create or reuse local self-signed dev certificate for CN=agentech and sign MSIX
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq "CN=agentech" } | Select-Object -First 1
if (-not $cert) {
    $cert = New-SelfSignedCertificate -Type Custom -Subject "CN=agentech" -KeyUsage DigitalSignature -FriendlyName "Unitoy Dev Code Signing" -CertStoreLocation "Cert:\CurrentUser\My" -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
}
$pfxPath = "$extSrc\unitoy-dev.pfx"
$cerPath = "$extSrc\unitoy-dev.cer"
$pwd = ConvertTo-SecureString -String "UnitoyDev2026!" -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath $pfxPath -Password $pwd | Out-Null
Export-Certificate -Cert $cert -FilePath $cerPath | Out-Null

& "$sdkBin\signtool.exe" sign /fd SHA256 /f $pfxPath /p "UnitoyDev2026!" $msixPath
if ($LASTEXITCODE -ne 0) { throw "signtool failed" }
Write-Host "Signed $msixPath"

# 5. Trust cert in CurrentUser\TrustedPeople (and LocalMachine if elevated) + Register Sparse MSIX
try { Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\CurrentUser\TrustedPeople" | Out-Null } catch {}
try { Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\LocalMachine\Root" | Out-Null } catch {}
try { Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null } catch {}

try {
    Get-AppxPackage -Name "Agentech.Unitoy.ShellExtension" -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue
    Add-AppxPackage -Path $msixPath -ExternalLocation $ExternalLocation -ForceApplicationShutdown
    Write-Host "Registered Windows 11 Sparse Package MSIX!"
} catch {
    Write-Warning "Sparse MSIX registration requires trusting $cerPath in LocalMachine\Root (run as Admin): $($_.Exception.Message)"
}
