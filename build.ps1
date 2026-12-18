param([switch]$Test)
$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try {
    $fx = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
    $hash = "CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B"
    $sdk = "build\WebView2"
    $out = "build\Crate"
    New-Item -ItemType Directory -Force -Path "$out\player" | Out-Null
    if ((Get-FileHash WebView2.zip -Algorithm SHA256).Hash -ne $hash) { throw "WebView2 package hash mismatch" }
    Expand-Archive -LiteralPath WebView2.zip -DestinationPath $sdk -Force
    Copy-Item "$sdk\lib\net462\Microsoft.Web.WebView2.Wpf.dll","$sdk\lib\net462\Microsoft.Web.WebView2.Core.dll","$sdk\runtimes\win-x64\native\WebView2Loader.dll" $out
    Copy-Item "$sdk\LICENSE.txt" "$out\WebView2-LICENSE.txt"
    Copy-Item "$sdk\NOTICE.txt" "$out\WebView2-NOTICE.txt"
    Copy-Item index.html,playlist.html "$out\player"
    Copy-Item Guide.txt "$out\Readme.txt"
    Copy-Item Sample.txt,LICENSE $out
    $refs = @("System.Drawing.dll","System.Web.dll","System.Web.Extensions.dll","System.Windows.Forms.dll","System.Xaml.dll",
        "$fx\WPF\PresentationFramework.dll","$fx\WPF\PresentationCore.dll","$fx\WPF\WindowsBase.dll",
        "$out\Microsoft.Web.WebView2.Core.dll","$out\Microsoft.Web.WebView2.Wpf.dll") | ForEach-Object { "/r:$_" }
    $options = @("/out:$out\Crate.exe")
    if ($Test) { $options = @("/out:$out\CrateChecks.exe","/define:PROJECT_TEST","ProjectChecks.cs") }
    & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 @refs @options Crate.cs Live.cs Preview.cs Replace.cs Projects.cs PlaylistImport.cs
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
} finally {
    Pop-Location
}
