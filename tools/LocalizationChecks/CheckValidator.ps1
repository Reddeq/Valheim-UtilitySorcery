param([string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$checkerProject = Join-Path $PSScriptRoot 'LocalizationChecks.csproj'
& $Dotnet build $checkerProject -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Localization validator build failed.' }
$checker = Join-Path $PSScriptRoot 'bin/Release/net8.0/LocalizationChecks.dll'
$fixtureRoot = Join-Path $repoRoot ('.tools/localization-validator/' + [guid]::NewGuid().ToString('N'))
$utf8 = [Text.UTF8Encoding]::new($false)
function Write-Fixture($root, $relative, $content) {
    $path = Join-Path $root $relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
    [IO.File]::WriteAllText($path, $content, $utf8)
}
$cases = @(
    @{ Name='valid'; Failure=$false; Pattern='0 error\(s\), 0 warning\(s\)' },
    @{ Name='invalid-json'; Failure=$true; Pattern='ERROR:' },
    @{ Name='duplicate-in-file'; Failure=$true; Pattern='duplicate key' },
    @{ Name='duplicate-across-files'; Failure=$true; Pattern='duplicate key' },
    @{ Name='legacy-json-key'; Failure=$true; Pattern='invalid key' },
    @{ Name='uppercase-key'; Failure=$true; Pattern='invalid key' },
    @{ Name='wrong-category'; Failure=$true; Pattern='wrong category file' },
    @{ Name='unknown-russian-key'; Failure=$true; Pattern='has no English translation' },
    @{ Name='bad-format'; Failure=$true; Pattern='invalid format' },
    @{ Name='nested-value'; Failure=$true; Pattern='expected a string' },
    @{ Name='empty-value'; Failure=$true; Pattern='empty translation' },
    @{ Name='missing-russian'; Failure=$false; Pattern='WARNING: Russian: missing' },
    @{ Name='different-arguments'; Failure=$true; Pattern='different argument indices' },
    @{ Name='reordered-arguments'; Failure=$false; Pattern='0 error' },
    @{ Name='legacy-code-token'; Failure=$true; Pattern='obsolete localization token' },
    @{ Name='missing-english-token'; Failure=$true; Pattern='referenced reddequs_ui_absent has no English' },
    @{ Name='token-outside-catalog'; Failure=$true; Pattern='token literal must be defined' },
    @{ Name='duplicate-catalog-token'; Failure=$true; Pattern='Duplicate localization catalog token' },
    @{ Name='missing-catalog'; Failure=$true; Pattern='Localization token catalog not found' },
    @{ Name='uncatalogued-translation'; Failure=$true; Pattern='has no token in SorceryLocalizationKeys' }
)
foreach ($case in $cases) {
    $root = Join-Path $fixtureRoot $case.Name
    foreach ($language in @('English', 'Russian')) {
        Write-Fixture $root "Translations/$language/ui.json" '{"reddequs_ui_fixture_title":"{0}: {1}"}'
    }
    $catalog = 'src/Localization/SorceryLocalizationKeys.cs'
    Write-Fixture $root $catalog 'const string Title = "$reddequs_ui_fixture_title";'
    switch ($case.Name) {
        'invalid-json' { Write-Fixture $root 'Translations/Russian/ui.json' '{' }
        'duplicate-in-file' { Write-Fixture $root 'Translations/Russian/ui.json' '{"reddequs_ui_fixture_title":"x","reddequs_ui_fixture_title":"y"}' }
        'duplicate-across-files' { Write-Fixture $root 'Translations/Russian/extra.json' '{"reddequs_ui_fixture_title":"x"}' }
        'legacy-json-key' { Write-Fixture $root 'Translations/Russian/ui.json' '{"rus_trance":"x"}' }
        'uppercase-key' { Write-Fixture $root 'Translations/Russian/ui.json' '{"reddequs_ui_Fixture_title":"x"}' }
        'wrong-category' { Write-Fixture $root 'Translations/Russian/items.json' '{"reddequs_ui_wrong_file":"x"}' }
        'unknown-russian-key' { Write-Fixture $root 'Translations/Russian/ui.json' '{"reddequs_ui_unknown":"x"}' }
        'bad-format' { Write-Fixture $root 'Translations/Russian/ui.json' '{"reddequs_ui_fixture_title":"broken {0"}' }
        'nested-value' { Write-Fixture $root 'Translations/Russian/ui.json' '{"reddequs_ui_fixture_title":{"text":"x"}}' }
        'empty-value' { Write-Fixture $root 'Translations/Russian/ui.json' '{"reddequs_ui_fixture_title":" "}' }
        'missing-russian' { Write-Fixture $root 'Translations/Russian/ui.json' '{}' }
        'different-arguments' { Write-Fixture $root 'Translations/Russian/ui.json' '{"reddequs_ui_fixture_title":"{0}: {2}"}' }
        'reordered-arguments' { Write-Fixture $root 'Translations/Russian/ui.json' '{"reddequs_ui_fixture_title":"{1}: {0}"}' }
        'legacy-code-token' { Write-Fixture $root 'src/Consumer.cs' 'const string Old = "$us_old_key";' }
        'missing-english-token' { Write-Fixture $root $catalog 'const string Title = "$reddequs_ui_fixture_title"; const string Absent = "$reddequs_ui_absent";' }
        'token-outside-catalog' { Write-Fixture $root 'src/Consumer.cs' 'const string Copy = "$reddequs_ui_fixture_title";' }
        'duplicate-catalog-token' { Write-Fixture $root $catalog 'const string Title = "$reddequs_ui_fixture_title"; const string Copy = "$reddequs_ui_fixture_title";' }
        'missing-catalog' { Move-Item -LiteralPath (Join-Path $root $catalog) -Destination (Join-Path $root 'src/Consumer.cs') }
        'uncatalogued-translation' { Write-Fixture $root 'Translations/English/items.json' '{"reddequs_item_fixture_name":"x"}' }
    }
    $result = & $Dotnet $checker $root
    $failed = $LASTEXITCODE -ne 0
    if ($failed -ne $case.Failure -or ($result -join "`n") -notmatch $case.Pattern) {
        throw "Unexpected validator result for $($case.Name): $result"
    }
    Write-Output "PASS: $($case.Name)"
}
Write-Output "Passed $($cases.Count) localization validator scenarios."
exit 0
