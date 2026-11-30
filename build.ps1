# Builds the VPM listing for the Hapyr Unity tools.
#   docs/packages/<name>-<version>.zip   one zip per package (package.json at the zip root, .meta files included)
#   docs/index.json                      the VPM listing (add its URL in VCC / ALCOM / vrc-get)
#   docs/index.html                      a small page with "Add to VCC" and download links
# .unitypackage files are exported from Unity (see README) into docs/downloads/.
# Usage:  powershell -ExecutionPolicy Bypass -File build.ps1 [-BaseUrl https://hapyrv.github.io/vpm]

param([string]$BaseUrl = "https://hapyrv.github.io/vpm")

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$docs = Join-Path $here "docs"
$out = Join-Path $docs "packages"
New-Item -ItemType Directory -Force $out, (Join-Path $docs "downloads") | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)

$listing = [ordered]@{
    name     = "Hapyr Tools"
    id       = "com.hapyr.vpm"
    url      = "$BaseUrl/index.json"
    author   = "Hapyr"
    packages = [ordered]@{}
}
$rows = @()

foreach ($dir in Get-ChildItem (Join-Path $here "Packages") -Directory | Sort-Object Name) {
    $pkgText = [IO.File]::ReadAllText((Join-Path $dir.FullName "package.json"))
    $pkg = $pkgText | ConvertFrom-Json
    $zipName = "$($pkg.name)-$($pkg.version).zip"
    $zipPath = Join-Path $out $zipName
    if (Test-Path $zipPath) { Remove-Item $zipPath }

    # Entries use forward slashes and sit at the zip root, as VPM expects.
    $zip = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($f in Get-ChildItem $dir.FullName -Recurse -File) {
            $rel = $f.FullName.Substring($dir.FullName.Length + 1).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $rel, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }

    $sha = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $entry = [ordered]@{}
    foreach ($p in $pkg.PSObject.Properties) { $entry[$p.Name] = $p.Value }
    $entry["url"] = "$BaseUrl/packages/$zipName"
    $entry["zipSHA256"] = $sha
    $listing.packages[$pkg.name] = [ordered]@{ versions = [ordered]@{ $pkg.version = $entry } }
    $rows += [pscustomobject]@{ Name = $pkg.name; Display = $pkg.displayName; Version = $pkg.version; Description = $pkg.description; Zip = $zipName }
    Write-Host ("{0,-26} {1,-7} {2}" -f $pkg.name, $pkg.version, $sha)
}

[IO.File]::WriteAllText((Join-Path $docs "index.json"), ($listing | ConvertTo-Json -Depth 10), $utf8)

# ---- .unitypackage per package: installs into Assets/Hapyr/<Tool>. A .unitypackage is a gzipped tar of <guid>/asset,
# <guid>/asset.meta and <guid>/pathname; the package's own .meta files give stable GUIDs, folders without one get a GUID
# derived from their path (the same in every build, so the packages can share Assets/Hapyr).
function Get-StableGuid([string]$key) {
    $md5 = [Security.Cryptography.MD5]::Create()
    ($md5.ComputeHash([Text.Encoding]::UTF8.GetBytes("hapyr-unitypackage:" + $key)) | ForEach-Object { $_.ToString("x2") }) -join ""
}
function Write-FolderMeta([string]$path, [string]$guid) {
    [IO.File]::WriteAllText($path, "fileFormatVersion: 2`nguid: $guid`nfolderAsset: yes`nDefaultImporter:`n  externalObjects: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n", $utf8)
}
$tarExe = Join-Path $env:SystemRoot "System32\tar.exe"
foreach ($dir in Get-ChildItem (Join-Path $here "Packages") -Directory | Sort-Object Name) {
    $pkg = [IO.File]::ReadAllText((Join-Path $dir.FullName "package.json")) | ConvertFrom-Json
    $tool = ($pkg.displayName -replace '^Hapyr\s+', '')
    $target = "Assets/Hapyr/$tool"
    $stage = Join-Path ([IO.Path]::GetTempPath()) ("hapyr-unitypackage-" + $pkg.name)
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory $stage | Out-Null
    $guids = @()
    function Add-Entry([string]$guid, [string]$assetPath, [string]$file, [string]$meta, [bool]$isFolder) {
        $d = Join-Path $stage $guid
        New-Item -ItemType Directory -Force $d | Out-Null
        if (-not $isFolder) { Copy-Item $file (Join-Path $d "asset") }
        if ($meta) { Copy-Item $meta (Join-Path $d "asset.meta") } else { Write-FolderMeta (Join-Path $d "asset.meta") $guid }
        [IO.File]::WriteAllText((Join-Path $d "pathname"), $assetPath, $utf8)
        $script:guids += $guid
    }
    Add-Entry (Get-StableGuid "Assets/Hapyr") "Assets/Hapyr" $null $null $true
    Add-Entry (Get-StableGuid $target) $target $null $null $true
    foreach ($item in Get-ChildItem $dir.FullName -Recurse | Where-Object { $_.Extension -ne ".meta" }) {
        $rel = $item.FullName.Substring($dir.FullName.Length + 1).Replace('\', '/')
        $meta = $item.FullName + ".meta"
        if (-not (Test-Path $meta)) { Write-Warning "no .meta for $rel (open the project in Unity once)"; continue }
        $guid = ((Get-Content $meta | Select-String '^guid:\s*(\w+)').Matches[0].Groups[1].Value)
        Add-Entry $guid "$target/$rel" $item.FullName $meta $item.PSIsContainer
    }
    $unityPkg = Join-Path $docs "downloads\$($pkg.name)-$($pkg.version).unitypackage"
    if (Test-Path $unityPkg) { Remove-Item $unityPkg }
    & $tarExe -czf $unityPkg -C $stage @guids
    if ($LASTEXITCODE -ne 0) { throw "tar failed for $($pkg.name)" }
    Remove-Item $stage -Recurse -Force
    Write-Host ("{0,-26} -> {1} ({2} entries)" -f $pkg.name, (Split-Path $unityPkg -Leaf), $guids.Count)
}

# ---- download page (Retroma Matcha colours; fonts only if installed locally, none are shipped)
function Esc([string]$s) { [System.Net.WebUtility]::HtmlEncode($s) }
$pastel = @("#64B4FF", "#C494FA", "#00C8B9", "#F383BB", "#F59145")
$cards = ""
$i = 0
foreach ($r in $rows) {
    $accent = $pastel[$i % $pastel.Count]; $i++
    $unity = "downloads/$($r.Name)-$($r.Version).unitypackage"
    $cards += @"
    <article style="--a:$accent">
      <h2>$(Esc $r.Display) <span>$(Esc $r.Version)</span></h2>
      <p>$(Esc $r.Description)</p>
      <p class="links"><a href="packages/$(Esc $r.Zip)">VPM zip</a> <a href="$(Esc $unity)">.unitypackage</a></p>
    </article>

"@
}
$add = "vcc://vpm/addRepo?url=" + [Uri]::EscapeDataString("$BaseUrl/index.json")
$html = @"
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Hapyr Tools for Unity</title>
<style>
  :root { --bg:#001017; --panel:#00171f; --raised:#001e2d; --accent:#2196f3; --link:#64b4ff; --title:#00c3dc; --text:#b4cbe2; --soft:#96b1cd; --muted:#7491ae; }
  * { box-sizing: border-box; }
  body { margin:0; background:var(--bg); color:var(--text); font:16px/1.55 "Retroma Matcha","Century Gothic",system-ui,sans-serif;
         background-image: radial-gradient(rgba(100,180,255,.18) 1px, transparent 1.5px); background-size: 20px 20px; }
  main { max-width: 860px; margin: 0 auto; padding: 48px 20px 64px; }
  h1, h2 { font-family: "Bauhaus 93","Retroma Matcha",system-ui,sans-serif; font-weight: normal; color: var(--title); margin: 0 0 8px; }
  h1 { font-size: 40px; }
  h2 { font-size: 24px; } h2 span { font-size: 14px; color: var(--muted); }
  p { margin: 0 0 12px; color: var(--soft); }
  a { color: var(--link); }
  .add { display:inline-block; margin: 8px 0 28px; padding: 10px 18px; border:1.5px solid var(--accent); border-radius: 8px; background: var(--raised);
         color: var(--text); text-decoration:none; box-shadow: 0 0 12px rgba(33,150,243,.35); }
  .add:hover { border-color: var(--title); color: var(--title); }
  code { background: var(--panel); padding: 2px 6px; border-radius: 4px; color: var(--text); word-break: break-all; }
  article { background: var(--panel); border: 1.5px solid var(--a); border-radius: 10px; padding: 18px 20px; margin: 0 0 16px;
            box-shadow: 0 0 10px color-mix(in srgb, var(--a) 30%, transparent); }
  article h2 { color: var(--a); }
  .links a { margin-right: 16px; }
  footer { margin-top: 32px; font-size: 13px; color: var(--muted); }
</style>
</head>
<body>
<main>
  <h1>Hapyr Tools for Unity</h1>
  <p>Editor tools for VRChat creators: tidy menus, a whole-editor theme and your own editor fonts. Unity 2022.3.</p>
  <a class="add" href="$(Esc $add)">Add to VCC</a>
  <p>Or add this listing by URL in VCC / ALCOM / vrc-get: <code>$(Esc "$BaseUrl/index.json")</code></p>
$cards  <footer>MIT licence. Retroma started from <a href="https://github.com/emarpiee/Retroma">Retroma</a>, an Obsidian theme by emarpiee (MIT).</footer>
</main>
</body>
</html>
"@
[IO.File]::WriteAllText((Join-Path $docs "index.html"), $html, $utf8)
Write-Host "Listing: $docs\index.json"
