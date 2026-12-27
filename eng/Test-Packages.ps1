param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Commit,
    [string]$Directory = (Join-Path $PSScriptRoot '../artifacts')
)
$ErrorActionPreference = 'Stop'
$ids = @('Further.DbRivet', 'Further.DbRivet.Contracts')
$packages = @(Get-ChildItem -LiteralPath $Directory -Filter '*.nupkg')
if ($packages.Count -ne $ids.Count) { throw 'Expected exactly two NuGet packages' }
$hashes = foreach ($id in $ids) {
    $file = Join-Path $Directory "$id.$Version.nupkg"
    $archive = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        $entry = $archive.Entries | Where-Object FullName -Like '*.nuspec'
        $reader = [IO.StreamReader]::new($entry.Open())
        try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $metadata = $manifest.package.metadata
        if ($metadata.id -ne $id -or $metadata.version -ne $Version) { throw "Wrong identity: $id" }
        if ($metadata.license.InnerText -ne 'MIT') { throw "Missing MIT license: $id" }
        if ($metadata.repository.commit -ne $Commit) { throw "Wrong repository commit: $id" }
        if ($metadata.repository.url -ne 'https://github.com/yinchang0626/Further.DbRivet.git') {
            throw "Wrong source repository: $id"
        }
        if (-not $archive.GetEntry('README.md') -or -not $archive.GetEntry('LICENSE')) {
            throw "Missing package documentation: $id"
        }
        if ($archive.Entries.FullName -match '(^|/)(\.github|TestResults|eng)/|Tests\.dll$') {
            throw "Unexpected development files in $id"
        }
        foreach ($framework in 'net10.0', 'net11.0') {
            if (-not $archive.GetEntry("lib/$framework/$id.dll")) { throw "Missing $framework library: $id" }
        }
        if ($id -eq 'Further.DbRivet') {
            $dependency = $metadata.dependencies.group.dependency | Where-Object id -EQ 'Further.DbRivet.Contracts'
            if (-not $dependency -or $dependency.version.Trim('[', ']') -ne $Version) {
                throw 'Contracts dependency must match the release version'
            }
        }
    } finally { $archive.Dispose() }
    '{0}  {1}' -f (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant(), [IO.Path]::GetFileName($file)
}
$hashes | Set-Content -LiteralPath (Join-Path $Directory 'SHA256SUMS') -Encoding utf8NoBOM
Write-Output "Verified both $Version packages from $Commit"
