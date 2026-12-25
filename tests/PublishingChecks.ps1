#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/Publishing.ps1')

# In-memory HTTP responses exercise the production request code without contacting
# repositories, allocating uploads, or using the user's credentials.
if (-not ('PublishingCheckHandler' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
public sealed class PublishingCheckRequest {
    public string Method, Url, Authorization, Md5;
    public byte[] Body;
}
public sealed class PublishingCheckHandler : HttpMessageHandler {
    public readonly Queue<HttpResponseMessage> Replies = new Queue<HttpResponseMessage>();
    public readonly List<PublishingCheckRequest> Requests = new List<PublishingCheckRequest>();
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) {
        Requests.Add(new PublishingCheckRequest {
            Method = request.Method.Method, Url = request.RequestUri.ToString(),
            Authorization = request.Headers.Authorization == null ? null : request.Headers.Authorization.ToString(),
            Md5 = request.Content == null || request.Content.Headers.ContentMD5 == null ? null : Convert.ToBase64String(request.Content.Headers.ContentMD5),
            Body = request.Content == null ? null : request.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
        });
        if (Replies.Count == 0) throw new InvalidOperationException("Unexpected HTTP request in publishing test");
        return Task.FromResult(Replies.Dequeue());
    }
}
'@
}
$script:checks = 0
function Assert-Check([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:checks++
}
function Assert-Fails([scriptblock]$Action, [string]$Expected) {
    $failed = $false
    try { & $Action | Out-Null } catch { $failed = $true; Assert-Check ($_.Exception.Message -like "*$Expected*") "Expected failure: $Expected" }
    Assert-Check $failed "Action must fail: $Expected"
}
function Add-Reply($Handler, [int]$Status, $Data = $null, [byte[]]$Bytes = $null, [string]$ETag = '', [string]$Redirect = '') {
    $response = [Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]$Status)
    $response.Content = if ($null -ne $Bytes) { [Net.Http.ByteArrayContent]::new($Bytes) }
        else { [Net.Http.StringContent]::new($(if ($null -eq $Data) { '' } else { $Data | ConvertTo-Json -Depth 12 -Compress })) }
    if ($ETag) { $response.Headers.ETag = [Net.Http.Headers.EntityTagHeaderValue]::new($ETag) }
    if ($Redirect) { $response.Headers.Location = [uri]$Redirect }
    $Handler.Replies.Enqueue($response)
}
function New-CheckClient {
    $handler = [PublishingCheckHandler]::new()
    return @{ Handler=$handler; Client=[Net.Http.HttpClient]::new($handler) }
}
function Add-UploadReplies($Handler, [int]$SubmitStatus = 200) {
    Add-Reply $Handler 404
    Add-Reply $Handler 201 $script:init
    Add-Reply $Handler 200 -ETag '"first"'
    Add-Reply $Handler 200 -ETag '"second"'
    Add-Reply $Handler 200 @{}
    Add-Reply $Handler $SubmitStatus @{package_version=$script:remote}
}

foreach ($scriptPath in @('publish.ps1','setup-publishing.ps1','tools/Publishing.ps1','tests/PublishingChecks.ps1')) {
    $tokens = $null; $errors = $null
    [void][Management.Automation.Language.Parser]::ParseFile((Join-Path $root $scriptPath), [ref]$tokens, [ref]$errors)
    Assert-Check (-not $errors) "PowerShell syntax: $scriptPath"
}
$directory = Join-Path $root ('.tools/publishing-checks/' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($directory) | Out-Null
$versionRoot = Join-Path $directory 'version-fixture'
[IO.Directory]::CreateDirectory((Join-Path $versionRoot 'src/Core')) | Out-Null
[IO.File]::WriteAllText((Join-Path $versionRoot 'ReddeqsUtilitySorcery.csproj'), '<Project><Version>1.0.0</Version></Project>')
[IO.File]::WriteAllText((Join-Path $versionRoot 'manifest.json'), '{"version_number": "1.0.0"}')
[IO.File]::WriteAllText((Join-Path $versionRoot 'src/Core/ModConstants.cs'), 'public const string PluginVersion = "1.0.0";')
Set-PublishingVersion $versionRoot 1.2.3
foreach ($versionPath in @('ReddeqsUtilitySorcery.csproj','manifest.json','src/Core/ModConstants.cs')) {
    Assert-Check ([IO.File]::ReadAllText((Join-Path $versionRoot $versionPath)).Contains('1.2.3')) "Version synchronized: $versionPath"
}
[IO.File]::WriteAllText((Join-Path $versionRoot 'src/Core/ModConstants.cs'), 'missing version declaration')
Assert-Fails { Set-PublishingVersion $versionRoot 2.0.0 } 'No versions were changed'
Assert-Check ([IO.File]::ReadAllText((Join-Path $versionRoot 'manifest.json')).Contains('1.2.3')) 'All version declarations are validated before writing any file'
$bytes = [byte[]](0..127)
$path = Join-Path $directory 'release.zip'
[IO.File]::WriteAllBytes($path, $bytes)
$archive = [pscustomobject]@{Path=$path;Length=$bytes.Length;Hash=(Get-FileHash $path -Algorithm SHA256).Hash;Name='Utility_Sorcery';Version='1.2.3'}
$token = ConvertTo-SecureString 'test-token-not-a-real-credential' -AsPlainText -Force
$platform = [pscustomobject]@{repository='https://thunderstore.io';namespace='example';categories=@('mods')}
$script:remote = @{namespace='example';name='Utility_Sorcery';version_number='1.2.3';download_url='https://thunderstore.io/package/download/example/Utility_Sorcery/1.2.3/'}
$script:init = @{user_media=@{uuid='456b379c-66ad-40cc-a0a6-a1f82522c1b2'};upload_urls=@(
    @{part_number=1;url='https://storage.example/part1?signed=example';offset=0;length=64},
    @{part_number=2;url='https://storage.example/part2?signed=example';offset=64;length=64})}

$test = New-CheckClient
try {
    Add-UploadReplies $test.Handler
    Add-Reply $test.Handler 200 $script:remote
    Add-Reply $test.Handler 302 -Redirect 'https://cdn.example/release.zip'
    Add-Reply $test.Handler 200 -Bytes $bytes
    $receiptPath = Join-Path $directory 'success.json'
    Publish-ReleaseArchive $test.Client Thunderstore $platform valheim $token $archive $receiptPath
    $receipt = Get-Content $receiptPath -Raw | ConvertFrom-Json
    Assert-Check ($receipt.status -eq 'verified') 'Successful publication verifies the downloaded ZIP'
    Assert-Check ($test.Handler.Replies.Count -eq 0) 'Full upload/finish/submit/read/download sequence consumed'
    $initBody = [Text.Encoding]::UTF8.GetString($test.Handler.Requests[1].Body) | ConvertFrom-Json
    Assert-Check ($initBody.file_size_bytes -eq 128 -and $initBody.filename -eq 'release.zip') 'Initiate request matches official file metadata contract'
    foreach ($request in $test.Handler.Requests) {
        if ($request.Url -like 'https://storage.example/*' -or $request.Url -like 'https://cdn.example/*' -or $request.Method -eq 'GET') {
            Assert-Check (-not $request.Authorization) 'Tokens are absent from chunk, download and public metadata requests'
        } else { Assert-Check ($request.Authorization -eq 'Bearer test-token-not-a-real-credential') 'API mutations receive only the test Bearer token' }
    }
    Assert-Check ([Convert]::ToHexString($test.Handler.Requests[2].Body) -eq [Convert]::ToHexString($bytes[0..63])) 'First chunk contains the exact first byte range'
    Assert-Check ([Convert]::ToHexString($test.Handler.Requests[3].Body) -eq [Convert]::ToHexString($bytes[64..127])) 'Second chunk contains the exact remaining byte range'
    $md5 = [Security.Cryptography.MD5]::Create()
    try { Assert-Check ($test.Handler.Requests[2].Md5 -eq [Convert]::ToBase64String($md5.ComputeHash([byte[]]$bytes[0..63]))) 'Chunk Content-MD5 matches transmitted bytes' }
    finally { $md5.Dispose() }
    $finish = [Text.Encoding]::UTF8.GetString($test.Handler.Requests[4].Body) | ConvertFrom-Json
    Assert-Check ($finish.parts[0].ETag -eq '"first"' -and $finish.parts[1].PartNumber -eq 2) 'Finish request has ETag and PartNumber receipts'
    $submit = [Text.Encoding]::UTF8.GetString($test.Handler.Requests[5].Body) | ConvertFrom-Json
    Assert-Check ($submit.author_name -eq 'example' -and $submit.community_categories.valheim[0] -eq 'mods') 'Submit preserves namespace and community categories'
    Assert-Check ('categories' -notin $submit.PSObject.Properties.Name) 'Thunderstore omits legacy categories resolved against the wrong default community'
    Assert-Check (-not ([IO.File]::ReadAllText($receiptPath).Contains('test-token'))) 'Publishing receipt contains no credential'
} finally { $test.Client.Dispose() }

$test = New-CheckClient
try {
    Add-Reply $test.Handler 200 $script:remote
    Add-Reply $test.Handler 200 -Bytes $bytes
    Publish-ReleaseArchive $test.Client Thunderstore $platform valheim $token $archive (Join-Path $directory 'existing.json')
    Assert-Check (@($test.Handler.Requests | Where-Object Method -ne GET).Count -eq 0) 'An existing identical release performs no upload or submit'
} finally { $test.Client.Dispose() }

$test = New-CheckClient
try {
    Add-Reply $test.Handler 200 $script:remote
    Add-Reply $test.Handler 200 -Bytes ([byte[]](1..128))
    Assert-Fails { Publish-ReleaseArchive $test.Client Thunderstore $platform valheim $token $archive (Join-Path $directory 'conflict.json') } 'different ZIP bytes'
    Assert-Check (@($test.Handler.Requests | Where-Object Method -ne GET).Count -eq 0) 'A conflicting remote version is never overwritten'
} finally { $test.Client.Dispose() }

$test = New-CheckClient
try {
    Add-UploadReplies $test.Handler 503
    $receiptPath = Join-Path $directory 'uncertain.json'
    Assert-Fails { Publish-ReleaseArchive $test.Client Thunderstore $platform valheim $token $archive $receiptPath } 'HTTP 503'
    Assert-Check ((Get-Content $receiptPath -Raw | ConvertFrom-Json).status -eq 'uncertain') 'Ambiguous submit is persisted'
    Add-Reply $test.Handler 404
    $before = $test.Handler.Requests.Count
    Assert-Fails { Publish-ReleaseArchive $test.Client Thunderstore $platform valheim $token $archive $receiptPath } 'still uncertain'
    Assert-Check ($test.Handler.Requests.Count -eq $before+1 -and $test.Handler.Requests[$before].Method -eq 'GET') 'Ambiguous submit retry checks status without another upload'
    $receipt = Get-Content $receiptPath -Raw | ConvertFrom-Json -AsHashtable
    $receipt.status = 'submitted'
    Write-PublishingReceipt $receiptPath $receipt
    Add-Reply $test.Handler 404
    Assert-Fails { Publish-ReleaseArchive $test.Client Thunderstore $platform valheim $token $archive $receiptPath } 'still uncertain'
    Assert-Check ($test.Handler.Replies.Count -eq 0) 'A crash after accepted submit also blocks blind re-submission'
} finally { $test.Client.Dispose() }

$test = New-CheckClient
try {
    Add-Reply $test.Handler 404
    Add-Reply $test.Handler 201 $script:init
    Add-Reply $test.Handler 403
    Add-Reply $test.Handler 200 @{}
    $receiptPath = Join-Path $directory 'failed.json'
    Assert-Fails { Publish-ReleaseArchive $test.Client Thunderstore $platform valheim $token $archive $receiptPath } 'Chunk 1 failed'
    Assert-Check ($test.Handler.Requests[-1].Url -like '*/abort-upload/') 'Failed chunk upload is aborted before submission'
    Assert-Check ((Get-Content $receiptPath -Raw | ConvertFrom-Json).status -eq 'failed') 'Pre-submit failure is retryable'
} finally { $test.Client.Dispose() }

$test = New-CheckClient
try {
    $receiptPath = Join-Path $directory 'changed.json'
    Write-PublishingReceipt $receiptPath @{sha256='different';status='verified';updatedUtc=$null}
    Assert-Fails { Publish-ReleaseArchive $test.Client Thunderstore $platform valheim $token $archive $receiptPath } 'different ZIP bytes'
    Assert-Check ($test.Handler.Requests.Count -eq 0) 'Local receipt rejects different bytes before making any request'
    Assert-Fails { Invoke-PublishingApi $test.Client 'https://untrusted.example' '/' -Token $token } 'Untrusted publishing repository'
    Assert-Check ($test.Handler.Requests.Count -eq 0) 'API tokens cannot be sent to an unconfigured origin'
    Add-Reply $test.Handler 302 -Redirect 'http://insecure.example/archive.zip'
    Assert-Fails { Test-RemoteArchive $test.Client 'https://cdn.example/release.zip' $archive.Hash } 'Unsafe archive download redirect'
} finally { $test.Client.Dispose() }

$currentManifest = Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
$package = Join-Path $root "bin/Thunderstore/Reddeq-$($currentManifest.name)-$($currentManifest.version_number).zip"
if (Test-Path -LiteralPath $package) {
    $validated = Read-ReleaseArchive $package $currentManifest.name $currentManifest.version_number
    Assert-Check ($validated.Length -gt 0) 'Existing real release ZIP passes file-list and integrity checks'
    Assert-Fails { Read-ReleaseArchive $package Wrong_Name $currentManifest.version_number } 'does not match'
    $extraAudio = Join-Path $directory 'unexpected-audio.zip'
    Copy-Item -LiteralPath $package -Destination $extraAudio
    $zip = [IO.Compression.ZipFile]::Open($extraAudio, [IO.Compression.ZipArchiveMode]::Update)
    try { [void]$zip.CreateEntry('BepInEx/plugins/Reddeq-UtilitySorcery/UtilitySorcery/Audio/Unexpected.dll') }
    finally { $zip.Dispose() }
    Assert-Fails { Read-ReleaseArchive $extraAudio $currentManifest.name $currentManifest.version_number } 'Unexpected release ZIP entry'
}
if ($IsWindows) {
    $credentialsPath = Join-Path $directory 'test-credentials.xml'
    @{Thunderstore=$token;Hexium=$token} | Export-Clixml -LiteralPath $credentialsPath
    $restored = Import-Clixml -LiteralPath $credentialsPath
    Assert-Check ($restored.Thunderstore -is [Security.SecureString]) 'Windows DPAPI credentials round-trip as SecureString'
    Assert-Check (-not ([IO.File]::ReadAllText($credentialsPath).Contains('test-token-not-a-real-credential'))) 'Credential file contains no plaintext test token'
}
function Write-RepackFixture([string]$Path, [string[]]$Dependencies, [string]$Payload) {
    $zip=[IO.Compression.ZipFile]::Open($Path,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach($entry in @(@{Name='manifest.json';Text=(@{name='Example';version_number='1.2.3';dependencies=$Dependencies}|ConvertTo-Json -Compress)},@{Name='payload.txt';Text=$Payload})) {
            $writer=[IO.StreamWriter]::new($zip.CreateEntry($entry.Name).Open())
            try{$writer.Write($entry.Text)}finally{$writer.Dispose()}
        }
    }finally{$zip.Dispose()}
}
$original=Join-Path $directory 'original.zip';$normalized=Join-Path $directory 'normalized.zip';$altered=Join-Path $directory 'altered.zip'
Write-RepackFixture $original @('denikson-BepInExPack_Valheim-5.4.2351','ValheimModding-Jotunn-2.30.2') 'identical content'
Write-RepackFixture $normalized @('ValheimModding-Jotunn-2.30.2') 'identical content'
Write-RepackFixture $altered @('ValheimModding-Jotunn-2.30.2') 'changed content'
$stream=[IO.File]::OpenRead($normalized)
try{Test-HexiumRepack $original $stream;Assert-Check $true 'Hexium may remove only its assumed BepInExPack dependency'}finally{$stream.Dispose()}
$stream=[IO.File]::OpenRead($altered)
try{Assert-Fails {Test-HexiumRepack $original $stream} 'Hexium file differs'}finally{$stream.Dispose()}
Write-Output "Passed $script:checks publishing checks. No live upload requests were made."
