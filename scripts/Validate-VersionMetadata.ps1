$Root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

$propsPath = Join-Path $Root 'Directory.Build.props'
$versionClassPath = Join-Path $Root 'BackupUI\VersionClass.cs'

$props = Get-Content $propsPath -Raw
$versionClass = Get-Content $versionClassPath -Raw

$propsMatch = [regex]::Match($props, '<ProductVersion>([^<]+)</ProductVersion>')
$fallbackMatch = [regex]::Match($versionClass, 'version_fallback_number\s*=\s*"([^"]+)"')
$changelogMatch = [regex]::Match($versionClass, 'Version\s+(\d+\.\d+\.\d+\.\d+)\s+')

if (-not $propsMatch.Success) {
	throw "Could not find ProductVersion in $propsPath"
}
if (-not $fallbackMatch.Success) {
	throw "Could not find version_fallback_number in $versionClassPath"
}
if (-not $changelogMatch.Success) {
	throw "Could not find a Version changelog entry in $versionClassPath"
}

$productVersion = $propsMatch.Groups[1].Value.Trim()
$fallbackVersion = $fallbackMatch.Groups[1].Value.Trim()
$latestChangelogVersion = $changelogMatch.Groups[1].Value.Trim()

$errors = @()
if ($fallbackVersion -ne $productVersion) {
	$errors += "Fallback version '$fallbackVersion' does not match ProductVersion '$productVersion'."
}
if ($latestChangelogVersion -ne $productVersion) {
	$errors += "Latest changelog version '$latestChangelogVersion' does not match ProductVersion '$productVersion'."
}

if ($errors.Count -gt 0) {
	throw ($errors -join "`n")
}

Write-Host "Version metadata validated: $productVersion"
