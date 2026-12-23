<#
.SYNOPSIS
    Fails when a file of a release holds a path or a word of the machine that built it.

.DESCRIPTION
    Compilers write source paths into binaries and debug files in UTF-8 or UTF-16, with either kind of slash, so each
    term is looked for in both encodings, with both slashes and without regard to case. The terms are given by the
    publishing script at run time (parent folder of the repository, user profile, optional private word list), never
    kept in the repository, so that the words being kept out of a release are not themselves published.

    A single-file executable may compress what it bundles, which would hide a path from this scan: the release builds
    switch the compression off (EnableCompressionInSingleFile=false in scripts/publish-release.ps1), and the scan reads
    the published folder, whose files are the ones that get bundled.

    Exit code 0 when no file holds a term, 1 when at least one does (each file and the first term it holds are listed
    on the error stream), 2 when the arguments are unusable.

.PARAMETER Folder
    The folder to scan, with every file below it.

.PARAMETER Terms
    The paths and words to look for, one argument each (the rest of the command line). A list joined by commas on the
    command line of `powershell -File` would reach the script as a single term.
#>
[CmdletBinding()]
param (
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Folder,
    [Parameter(Mandatory = $true, Position = 1, ValueFromRemainingArguments = $true)]
    [string[]]$Terms
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Folder -PathType Container)) {
    [Console]::Error.WriteLine("Folder not found: $Folder")
    exit 2
}

# Latin-1 maps each byte to one character, so a byte pattern is searched as text without decoding the file as UTF-8.
$byteText = [System.Text.Encoding]::GetEncoding(28591)

function Get-TermPatterns {
    param ([string]$Term)

    $spellings = @($Term, $Term.Replace('\', '/'), $Term.Replace('/', '\')) | Select-Object -Unique
    foreach ($spelling in $spellings) {
        $byteText.GetString([System.Text.Encoding]::UTF8.GetBytes($spelling))
        $byteText.GetString([System.Text.Encoding]::Unicode.GetBytes($spelling))
    }
}

$patterns = @(foreach ($term in ($Terms | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique)) {
    [pscustomobject]@{ Term = $term; Texts = @(Get-TermPatterns -Term $term) }
})
if ($patterns.Count -eq 0) {
    [Console]::Error.WriteLine("No term was given: an empty list would let every release pass.")
    exit 2
}

$root = (Resolve-Path -LiteralPath $Folder).Path.TrimEnd('\', '/')
$found = 0
foreach ($file in (Get-ChildItem -LiteralPath $root -File -Recurse | Sort-Object FullName)) {
    $content = $byteText.GetString([System.IO.File]::ReadAllBytes($file.FullName))
    $match = $patterns | Where-Object {
        $texts = $_.Texts
        $texts | Where-Object { $content.IndexOf($_, [System.StringComparison]::OrdinalIgnoreCase) -ge 0 }
    } | Select-Object -First 1
    if ($null -ne $match) {
        $found++
        $relative = $file.FullName.Substring($root.Length + 1).Replace('\', '/')
        [Console]::Error.WriteLine("$relative holds $($match.Term)")
    }
}

if ($found -gt 0) { exit 1 }
Write-Host "No path or word of the build machine in $root." -ForegroundColor Green
exit 0
