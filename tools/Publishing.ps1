#requires -Version 7.2
# Protocol references: thunderstore-cli/ThunderstoreCLI/API/ApiHelper.cs,
# Models/PublishModels.cs and https://hexium.gg/api/openapi.json.
Set-StrictMode -Version Latest

function Set-PublishingVersion {
    param([string]$ProjectRoot,
        [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')][string]$Version)
    $definitions = @(
        @{ Path='ReddeqsUtilitySorcery.csproj'; Pattern='(<Version>)[^<]+(</Version>)' },
        @{ Path='manifest.json'; Pattern='("version_number"\s*:\s*")[^"]+(")' },
        @{ Path='src/Core/ModConstants.cs'; Pattern='(public const string PluginVersion\s*=\s*")[^"]+(")' }
    )
    $changes = @()
    foreach ($definition in $definitions) {
        $path = Join-Path $ProjectRoot $definition.Path
        $text = [IO.File]::ReadAllText($path)
        if ([regex]::Matches($text, $definition.Pattern).Count -ne 1) { throw "Expected exactly one version declaration in $($definition.Path). No versions were changed." }
        $replacement = [regex]::Replace($text, $definition.Pattern, [Text.RegularExpressions.MatchEvaluator]{ param($match) $match.Groups[1].Value + $Version + $match.Groups[2].Value })
        $changes += @{Path=$path;Original=$text;Replacement=$replacement}
    }
    foreach ($change in $changes) {
        if ($change.Original -cne $change.Replacement) { [IO.File]::WriteAllText($change.Path, $change.Replacement, [Text.UTF8Encoding]::new($false)) }
    }
}

function New-PublishingClient {
    $handler = [Net.Http.HttpClientHandler]::new()
    # Never forward a team token through a redirect to another origin.
    $handler.AllowAutoRedirect = $false
    $networkPath = Join-Path (Split-Path -Parent $PSScriptRoot) '.tools/publishing/network.json'
    if (Test-Path -LiteralPath $networkPath) {
        $network = Get-Content -LiteralPath $networkPath -Raw | ConvertFrom-Json
        $handler.Proxy = [Net.WebProxy]::new([uri]$network.proxy)
        $handler.UseProxy = $true
    }
    $client = [Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromMinutes(10)
    $client.DefaultRequestHeaders.UserAgent.ParseAdd('UtilitySorcery-Release/1.0')
    return $client
}

function Invoke-PublishingApi {
    param([Net.Http.HttpClient]$Client, [string]$Repository, [string]$Path,
        [string]$Method = 'GET', $Body, [Security.SecureString]$Token)
    if ($Repository -notin @('https://thunderstore.io', 'https://hexium.gg')) {
        throw 'Untrusted publishing repository.'
    }
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Method), "$Repository$Path")
    $response = $null
    try {
        if ($Token) {
            $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Token)
            try {
                $request.Headers.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new(
                    'Bearer', [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer))
            } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
        }
        if ($null -ne $Body) {
            $request.Content = [Net.Http.StringContent]::new(
                ($Body | ConvertTo-Json -Depth 12 -Compress), [Text.Encoding]::UTF8, 'application/json')
        }
        try { $response = $Client.SendAsync($request).GetAwaiter().GetResult() }
        catch { throw "Network request failed: $Method $Repository$Path. Check remote status before retrying a submission." }
        $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        $data = $null
        # Error bodies can contain request data. Report only HTTP status, never raw server output.
        if ($response.IsSuccessStatusCode -and -not [string]::IsNullOrWhiteSpace($text)) {
            try { $data = ConvertFrom-Json -InputObject $text }
            catch { throw "Invalid JSON response: $Method $Repository$Path" }
        }
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Data = $data }
    } finally {
        if ($response) { $response.Dispose() }
        $request.Dispose()
    }
}

function Assert-PublishingResponse {
    param($Response, [string]$Operation, [int[]]$Expected = @(200))
    if ($Response.Status -notin $Expected) { throw "$Operation failed: HTTP $($Response.Status)." }
}

function Get-PublishedVersion {
    param($Client, $Platform, [string]$Name, [string]$Version)
    $result = Invoke-PublishingApi -Client $Client -Repository $Platform.repository -Path "/api/experimental/package/$($Platform.namespace)/$Name/$Version/?release_check=$([DateTime]::UtcNow.Ticks)"
    if ($result.Status -eq 404) { return $null }
    Assert-PublishingResponse $result 'Read published version'
    if ($result.Data.namespace -cne $Platform.namespace -or $result.Data.name -cne $Name -or $result.Data.version_number -cne $Version) {
        throw 'Repository returned a different package identity.'
    }
    return $result.Data
}

function Test-PublishingAccess {
    param($Client, [string]$Name, $Platform, [string]$Community, [Security.SecureString]$Token)
    $categories = Invoke-PublishingApi -Client $Client -Repository $Platform.repository -Path "/api/experimental/community/$Community/category/"
    Assert-PublishingResponse $categories "$Name category lookup"
    if (@($Platform.categories).Count -eq 0) { throw "$Name has no configured categories." }
    foreach ($category in $Platform.categories) {
        if ($category -cnotin @($categories.Data.results.slug)) { throw "$Name has an unknown category: $category" }
    }
    if ($Name -eq 'Thunderstore') {
        $result = Invoke-PublishingApi -Client $Client -Repository $Platform.repository -Path '/api/experimental/current-user/' -Token $Token
        Assert-PublishingResponse $result 'Thunderstore authentication'
        if ($Platform.namespace -cnotin @($result.Data.teams)) { throw 'Thunderstore token does not belong to the configured team.' }
    } else {
        # Hexium has no documented read-only identity endpoint. Its authenticated upload
        # validator rejects an empty object before allocating any upload (400 vs 401).
        $result = Invoke-PublishingApi -Client $Client -Repository $Platform.repository -Path '/api/experimental/usermedia/initiate-upload/' -Method POST -Body @{} -Token $Token
        Assert-PublishingResponse $result 'Hexium authentication/validation-only preflight' @(400)
    }
    Write-Output "$Name access OK; team $($Platform.namespace); categories OK."
}

function Read-ReleaseArchive {
    param([string]$Path, [string]$Name, [string]$Version)
    $file = Get-Item -LiteralPath $Path
    if ($file.Length -gt 512MB) { throw 'Release ZIP exceeds the 512 MB publishing limit.' }
    $zip = [IO.Compression.ZipFile]::OpenRead($file.FullName)
    try {
        $names = @($zip.Entries.FullName)
        if (@($names | Sort-Object -Unique).Count -ne $names.Count) { throw 'Duplicate ZIP entries.' }
        foreach ($required in @('manifest.json', 'README.md', 'icon.png', 'BepInEx/plugins/Reddeq-UtilitySorcery/UtilitySorcery/UtilitySorcery.dll')) {
            if ($required -cnotin $names) { throw "Release ZIP is missing $required" }
        }
        foreach ($entry in $names) {
            if ($entry -cnotin @('manifest.json','README.md','icon.png','CHANGELOG.md','BepInEx/plugins/Reddeq-UtilitySorcery/UtilitySorcery/UtilitySorcery.dll') -and
                $entry -cnotmatch '^BepInEx/plugins/Reddeq-UtilitySorcery/UtilitySorcery/Translations/(English|Russian)/(abilities|core|creatures|items|ui|effects)\.json$') {
                throw "Unexpected release ZIP entry: $entry"
            }
        }
        $reader = [IO.StreamReader]::new($zip.GetEntry('manifest.json').Open())
        try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($manifest.name -cne $Name -or $manifest.version_number -cne $Version) { throw 'Release ZIP name/version does not match the project.' }
        $temporaryDll = Join-Path ([IO.Path]::GetTempPath()) ("UtilitySorcery-publish-$([guid]::NewGuid().ToString('N')).dll")
        try {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('BepInEx/plugins/Reddeq-UtilitySorcery/UtilitySorcery/UtilitySorcery.dll'), $temporaryDll)
            if ([Reflection.AssemblyName]::GetAssemblyName($temporaryDll).Version.ToString(3) -cne $Version) {
                throw 'DLL assembly version does not match the release manifest.'
            }
        } finally { if (Test-Path -LiteralPath $temporaryDll) { Remove-Item -LiteralPath $temporaryDll } }
        foreach ($language in @('English','Russian')) {
            if (-not @($names | Where-Object { $_ -clike "*/Translations/$language/*.json" }).Count) { throw "Missing $language translations." }
        }
        # Read every compressed entry; a corrupt or partially written archive must fail before upload.
        foreach ($entry in $zip.Entries) {
            $stream = $entry.Open()
            try { $stream.CopyTo([IO.Stream]::Null) } finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
    return [pscustomobject]@{ Path=$file.FullName; Length=$file.Length; Hash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash; Name=$Name; Version=$Version }
}

function Assert-PublishingDeployment {
    param([string]$ProjectRoot)
    $localPath = Join-Path $ProjectRoot 'Build.local.props'
    if (-not (Test-Path -LiteralPath $localPath)) { throw 'Build.local.props is required to verify Test deployment.' }
    [xml]$localProps = Get-Content -LiteralPath $localPath -Raw
    $testPathNode = $localProps.SelectSingleNode('/Project/PropertyGroup/TestProfilePluginPath')
    if (-not $testPathNode -or [string]::IsNullOrWhiteSpace($testPathNode.InnerText)) { throw 'TestProfilePluginPath must be configured for release preparation.' }
    $testPath = $testPathNode.InnerText
    $builtDll = Join-Path $ProjectRoot 'bin/Release/netstandard2.1/UtilitySorcery.dll'
    if ((Get-FileHash -LiteralPath $builtDll -Algorithm SHA256).Hash -cne (Get-FileHash -LiteralPath (Join-Path $testPath 'UtilitySorcery.dll') -Algorithm SHA256).Hash) {
        throw 'Test profile DLL does not match the Release build.'
    }
    $translations = Join-Path $ProjectRoot 'Translations'
    $files = @(Get-ChildItem -LiteralPath $translations -Recurse -Filter '*.json')
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($translations.Length + 1)
        if ((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -cne
            (Get-FileHash -LiteralPath (Join-Path (Join-Path $testPath 'Translations') $relative) -Algorithm SHA256).Hash) {
            throw "Test profile translation differs: $relative"
        }
    }
    Write-Output "Test deployment verified: DLL and $($files.Count) translations match Release sources."
}

function Write-PublishingReceipt {
    param([string]$Path, $Receipt)
    [IO.Directory]::CreateDirectory((Split-Path -Parent $Path)) | Out-Null
    $Receipt.updatedUtc = [DateTime]::UtcNow.ToString('o')
    [IO.File]::WriteAllText("$Path.tmp", ($Receipt | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath "$Path.tmp" -Destination $Path -Force
}

function Test-HexiumRepack {
    param([string]$LocalPath, [IO.Stream]$RemoteStream)
    $local = [IO.Compression.ZipFile]::OpenRead($LocalPath)
    $remote = [IO.Compression.ZipArchive]::new($RemoteStream, [IO.Compression.ZipArchiveMode]::Read, $true)
    try {
        if ($local.Entries.Count -ne $remote.Entries.Count) { throw 'Hexium repack has a different file count.' }
        foreach ($entry in $local.Entries) {
            $other = $remote.GetEntry($entry.FullName)
            if (-not $other) { throw "Hexium repack is missing $($entry.FullName)." }
            if ($entry.FullName -eq 'manifest.json') {
                $aReader=[IO.StreamReader]::new($entry.Open()); $bReader=[IO.StreamReader]::new($other.Open())
                try { $a=$aReader.ReadToEnd()|ConvertFrom-Json -AsHashtable; $b=$bReader.ReadToEnd()|ConvertFrom-Json -AsHashtable }
                finally { $aReader.Dispose();$bReader.Dispose() }
                if ((($a.Keys|Sort-Object) -join ',') -cne (($b.Keys|Sort-Object) -join ',')) { throw 'Hexium manifest fields changed.' }
                foreach ($key in $a.Keys) {
                    # Hexium officially removes the assumed BepInExPack dependency.
                    $left=$a[$key];$right=$b[$key]
                    if ($key -eq 'dependencies') {
                        $left=@($left|Where-Object {$_ -notmatch '^denikson-BepInExPack_Valheim-'}|Sort-Object)
                        $right=@($right|Where-Object {$_ -notmatch '^denikson-BepInExPack_Valheim-'}|Sort-Object)
                    }
                    if (($left|ConvertTo-Json -Depth 12 -Compress) -cne ($right|ConvertTo-Json -Depth 12 -Compress)) { throw "Unexpected Hexium manifest change: $key" }
                }
            } else {
                $aStream=$entry.Open();$bStream=$other.Open();$sha=[Security.Cryptography.SHA256]::Create()
                try { if ([Convert]::ToHexString($sha.ComputeHash($aStream)) -cne [Convert]::ToHexString($sha.ComputeHash($bStream))) { throw "Hexium file differs: $($entry.FullName)" } }
                finally {$aStream.Dispose();$bStream.Dispose();$sha.Dispose()}
            }
        }
    } finally {$remote.Dispose();$local.Dispose()}
}

function Test-RemoteArchive {
    param($Client, [string]$Url, [string]$ExpectedHash, [string]$LocalArchivePath, [switch]$AllowHexiumRepack)
    $uri = [uri]$Url
    if ($uri.Scheme -ne 'https' -or $uri.UserInfo) { throw 'Repository returned an invalid HTTPS download URL.' }
    # No credentials accompany package downloads or presigned chunk requests.
    $response = $null
    try {
        for ($redirect = 0; $redirect -le 5; $redirect++) {
            try { $response = $Client.GetAsync($uri, [Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult() }
            catch { throw 'Remote archive verification failed due to a network error.' }
            if ([int]$response.StatusCode -notin @(301,302,303,307,308)) { break }
            if ($redirect -eq 5 -or -not $response.Headers.Location) { throw 'Invalid or excessive archive download redirects.' }
            $uri = [uri]::new($uri, $response.Headers.Location)
            if ($uri.Scheme -ne 'https' -or $uri.UserInfo) { throw 'Unsafe archive download redirect.' }
            $response.Dispose()
            $response = $null
        }
        if (-not $response.IsSuccessStatusCode) { throw "Remote archive verification failed: HTTP $([int]$response.StatusCode)." }
        $stream = $response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
        $sha = [Security.Cryptography.SHA256]::Create()
        $buffer=$null
        try {
            if ($AllowHexiumRepack) { $buffer=[IO.MemoryStream]::new();$stream.CopyTo($buffer);$buffer.Position=0;$hash=[Convert]::ToHexString($sha.ComputeHash($buffer)) }
            else { $hash = [Convert]::ToHexString($sha.ComputeHash($stream)) }
            if ($hash -cne $ExpectedHash) {
                if ($AllowHexiumRepack -and $LocalArchivePath -and $uri.Host -eq 'cdn.hexium.gg') {
                    $buffer.Position=0;Test-HexiumRepack $LocalArchivePath $buffer
                    Write-Output 'Hexium archive contents verified; only ZIP packaging and the assumed BepInEx dependency may differ.'
                } else { throw 'This version exists remotely with different ZIP bytes. Use a new version; it will not be overwritten.' }
            }
        } finally { if($buffer){$buffer.Dispose()};$sha.Dispose();$stream.Dispose() }
    } finally { if ($response) { $response.Dispose() } }
}

function Send-PublishingChunkWithCurl {
    param([uri]$Uri, [byte[]]$Bytes, [int]$PartNumber, [string]$Md5)
    $curl = Get-Command curl.exe -ErrorAction SilentlyContinue
    if (-not $curl) { throw 'Native chunk transfer failed and Windows curl is unavailable.' }
    $temporaryChunk = Join-Path ([IO.Path]::GetTempPath()) ("UtilitySorcery-chunk-$([guid]::NewGuid().ToString('N')).bin")
    $process = [Diagnostics.Process]::new()
    try {
        [IO.File]::WriteAllBytes($temporaryChunk, $Bytes)
        $process.StartInfo = [Diagnostics.ProcessStartInfo]::new($curl.Source, '--silent --show-error --http1.1 --limit-rate 1M --connect-timeout 30 --max-time 300 --config -')
        $process.StartInfo.UseShellExecute = $false
        $process.StartInfo.CreateNoWindow = $true
        $process.StartInfo.RedirectStandardInput = $true
        $process.StartInfo.RedirectStandardOutput = $true
        $process.StartInfo.RedirectStandardError = $true
        [void]$process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        # Signed URL goes through stdin, never command arguments or a config file.
        $settings = @(
            ('url = "{0}"' -f $Uri.AbsoluteUri), 'request = "PUT"',
            ('upload-file = "{0}"' -f $temporaryChunk.Replace('\','/')),
            ('header = "Content-MD5: {0}"' -f $Md5), 'header = "Expect: 100-continue"',
            'header = "Content-Type: application/octet-stream"',
            'dump-header = "-"', 'output = "NUL"', 'write-out = "\n%{http_code}"'
        )
        $networkPath = Join-Path (Split-Path -Parent $PSScriptRoot) '.tools/publishing/network.json'
        if (Test-Path -LiteralPath $networkPath) {
            $network = Get-Content -LiteralPath $networkPath -Raw | ConvertFrom-Json
            $settings += ('proxy = "{0}"' -f ($network.proxy -replace '^socks5:', 'socks5h:'))
        }
        $settings = $settings -join "`n"
        $process.StandardInput.WriteLine($settings)
        $process.StandardInput.Close()
        $process.WaitForExit()
        $headers = $stdout.GetAwaiter().GetResult()
        $transportError = $stderr.GetAwaiter().GetResult() -replace 'https?://\S+', '[URL omitted]'
        if ($process.ExitCode -ne 0) { throw "Chunk $PartNumber curl transfer failed (exit $($process.ExitCode)): $transportError" }
        $status = [regex]::Match($headers, '(?m)^(\d{3})$').Groups[1].Value
        $etag = [regex]::Match($headers, '(?im)^ETag:\s*([^\r\n]+)').Groups[1].Value.Trim()
        if ($status -notmatch '^2\d\d$' -or -not $etag) { throw "Chunk $PartNumber curl response failed: HTTP $status or missing ETag." }
        return @{ETag=$etag;PartNumber=$PartNumber}
    } finally { $process.Dispose(); if (Test-Path -LiteralPath $temporaryChunk) { Remove-Item -LiteralPath $temporaryChunk } }
}

function Send-PublishingChunk {
    param($Client, $Part, [IO.FileStream]$Stream)
    $uri = [uri]$Part.url
    if ($uri.Scheme -ne 'https' -or $uri.UserInfo) { throw 'Invalid HTTPS chunk destination.' }
    [void]$Stream.Seek([long]$Part.offset, [IO.SeekOrigin]::Begin)
    $bytes = [byte[]]::new([int]$Part.length)
    $read = 0
    while ($read -lt $bytes.Length) {
        $count = $Stream.Read($bytes, $read, $bytes.Length - $read)
        if ($count -eq 0) { throw 'Unexpected end of release ZIP.' }
        $read += $count
    }
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Put, $uri)
    $request.Content = [Net.Http.ByteArrayContent]::new($bytes)
    $md5 = [Security.Cryptography.MD5]::Create()
    try { $request.Content.Headers.ContentMD5 = $md5.ComputeHash($bytes) } finally { $md5.Dispose() }
    $response = $null
    try {
        try { $response = $Client.SendAsync($request).GetAwaiter().GetResult() }
        catch {
            # Retrying a storage part is idempotent; no package submission occurs here.
            Write-Warning "Retrying chunk $($Part.part_number) via Windows curl after native transport failure."
            return Send-PublishingChunkWithCurl $uri $bytes ([int]$Part.part_number) ([Convert]::ToBase64String($request.Content.Headers.ContentMD5))
        }
        if (-not $response.IsSuccessStatusCode -or -not $response.Headers.ETag) { throw "Chunk $($Part.part_number) failed or returned no ETag." }
        return @{ ETag=$response.Headers.ETag.Tag; PartNumber=[int]$Part.part_number }
    } finally { if ($response) { $response.Dispose() }; $request.Dispose() }
}

function Publish-ReleaseArchive {
    param($Client, [string]$Name, $Platform, [string]$Community, [Security.SecureString]$Token,
        $Archive, [string]$ReceiptPath)
    $receipt = @{ target=$Name; namespace=$Platform.namespace; package=$Archive.Name; version=$Archive.Version;
        sha256=$Archive.Hash; status='starting'; uploadUuid=$null; downloadUrl=$null; hidden=$null; updatedUtc=$null }
    if (Test-Path -LiteralPath $ReceiptPath) {
        $saved = Get-Content -LiteralPath $ReceiptPath -Raw | ConvertFrom-Json
        if ($saved.sha256 -cne $Archive.Hash) { throw "$Name already has a receipt for different ZIP bytes at this version. Use a new version." }
        if ($saved.status -in @('submitting','submitted','uncertain','pending_validation')) {
            $remote = Get-PublishedVersion $Client $Platform $Archive.Name $Archive.Version
            if (-not $remote) {
                if ($Name -eq 'Hexium' -and $saved.status -in @('submitted','pending_validation') -and
                    $saved.target -ceq $Name -and $saved.namespace -ceq $Platform.namespace -and
                    $saved.package -ceq $Archive.Name -and $saved.version -ceq $Archive.Version) {
                    $receipt.status = 'pending_validation'
                    $receipt.uploadUuid = $saved.uploadUuid
                    $receipt.downloadUrl = $saved.downloadUrl
                    $receipt.hidden = $saved.hidden
                    Write-PublishingReceipt $ReceiptPath $receipt
                    Write-Warning 'Hexium already accepted this exact archive; public visibility is pending manual validation. No duplicate upload.'
                    return
                }
                throw "$Name submission outcome is still uncertain. Check the website before manually clearing its receipt."
            }
        }
    }
    $existing = Get-PublishedVersion $Client $Platform $Archive.Name $Archive.Version
    if ($existing) {
        Test-RemoteArchive $Client $existing.download_url $Archive.Hash -LocalArchivePath $Archive.Path -AllowHexiumRepack:($Name -eq 'Hexium')
        $receipt.status = 'verified'
        Write-PublishingReceipt $ReceiptPath $receipt
        Write-Output "$Name already has the identical release; skipped."
        return
    }
    $stream = [IO.File]::Open($Archive.Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    $submitted = $false
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $actualHash = [Convert]::ToHexString($sha.ComputeHash($stream)) } finally { $sha.Dispose() }
        if ($actualHash -cne $Archive.Hash) { throw 'Release ZIP changed after validation. Prepare it again.' }
        [void]$stream.Seek(0, [IO.SeekOrigin]::Begin)
        $receipt.status = 'uploading'
        Write-PublishingReceipt $ReceiptPath $receipt
        $init = Invoke-PublishingApi -Client $Client -Repository $Platform.repository -Path '/api/experimental/usermedia/initiate-upload/' -Method POST -Token $Token -Body @{
            filename=[IO.Path]::GetFileName($Archive.Path); file_size_bytes=$Archive.Length
        }
        Assert-PublishingResponse $init "$Name initiate upload" @(201)
        $uuid = [guid]::Parse($init.Data.user_media.uuid).ToString()
        $receipt.uploadUuid = $uuid
        Write-PublishingReceipt $ReceiptPath $receipt
        $parts = @($init.Data.upload_urls | Sort-Object offset)
        $offset = 0L
        $numbers = [Collections.Generic.HashSet[int]]::new()
        foreach ($part in $parts) {
            if ([long]$part.offset -ne $offset -or [long]$part.length -le 0 -or [long]$part.length -gt 512MB -or
                -not $numbers.Add([int]$part.part_number) -or [int]$part.part_number -lt 1) { throw 'Invalid upload chunk layout.' }
            $offset += [long]$part.length
        }
        if ($parts.Count -eq 0 -or $offset -ne $Archive.Length) { throw 'Upload chunk lengths do not match the release ZIP.' }
        $completed = @(foreach ($part in $parts) { Send-PublishingChunk $Client $part $stream })
        $finish = Invoke-PublishingApi -Client $Client -Repository $Platform.repository -Path "/api/experimental/usermedia/$uuid/finish-upload/" -Method POST -Token $Token -Body @{parts=$completed}
        Assert-PublishingResponse $finish "$Name finish upload"
        $receipt.status = 'submitting'
        Write-PublishingReceipt $ReceiptPath $receipt
        # Record the intent BEFORE the request: after an ambiguous timeout never resubmit blindly.
        $submitted = $true
        $metadata = @{
            author_name=$Platform.namespace; upload_uuid=$uuid; communities=@($Community);
            community_categories=@{ $Community=@($Platform.categories) }; has_nsfw_content=$false
        }
        # Thunderstore's legacy categories field resolves against the domain's default
        # community, even when community_categories already specifies Valheim.
        if ($Name -eq 'Hexium') { $metadata.categories = @($Platform.categories) }
        $result = Invoke-PublishingApi -Client $Client -Repository $Platform.repository -Path '/api/experimental/submission/submit/' -Method POST -Token $Token -Body $metadata
        if ($result.Status -ge 400 -and $result.Status -lt 500) { $submitted = $false }
        Assert-PublishingResponse $result "$Name submit release" @(200,201)
        if ($result.Data.package_version.namespace -cne $Platform.namespace -or
            $result.Data.package_version.name -cne $Archive.Name -or $result.Data.package_version.version_number -cne $Archive.Version) {
            throw 'Submission response has a different package identity.'
        }
        $receipt.status = 'submitted'
        $receipt.downloadUrl = $result.Data.package_version.download_url
        $hiddenProperty = $result.Data.PSObject.Properties['hidden']
        if ($hiddenProperty) { $receipt.hidden = $hiddenProperty.Value }
        Write-PublishingReceipt $ReceiptPath $receipt
        if ($Name -eq 'Hexium' -and $receipt.hidden -eq $true) {
            $receipt.status = 'pending_validation'
            Write-PublishingReceipt $ReceiptPath $receipt
            Write-Warning 'Hexium accepted the archive as hidden. Manual validation is required before public download verification.'
            return
        }
        Write-Output "$Name submission accepted; checking repository processing and download."
        $remote = $null
        for ($attempt = 0; $attempt -lt 12; $attempt++) {
            $remote = Get-PublishedVersion $Client $Platform $Archive.Name $Archive.Version
            if ($remote) { break }
            Start-Sleep -Seconds 5
        }
        if (-not $remote) {
            if ($Name -eq 'Hexium') {
                $receipt.status = 'pending_validation'
                Write-PublishingReceipt $ReceiptPath $receipt
                Write-Warning 'Hexium accepted the archive, but the version is not public yet. Check manual validation in Hexium; no public download verification performed.'
                return
            }
            throw 'Submission accepted but version not yet readable. Retry later after repository processing.'
        }
        Test-RemoteArchive $Client $remote.download_url $Archive.Hash -LocalArchivePath $Archive.Path -AllowHexiumRepack:($Name -eq 'Hexium')
        $receipt.status = 'verified'
        Write-PublishingReceipt $ReceiptPath $receipt
        Write-Output "$Name uploaded and SHA-256 verified."
    } catch {
        $receipt.status = if ($submitted -and $receipt.status -eq 'submitted') { 'submitted' } elseif ($submitted) { 'uncertain' } else { 'failed' }
        Write-PublishingReceipt $ReceiptPath $receipt
        if (-not $submitted -and $receipt.uploadUuid) {
            try {
                $abort = Invoke-PublishingApi -Client $Client -Repository $Platform.repository -Path "/api/experimental/usermedia/$($receipt.uploadUuid)/abort-upload/" -Method POST -Token $Token
                Assert-PublishingResponse $abort "$Name abort incomplete upload"
            } catch { Write-Warning "$Name incomplete upload could not be aborted; it will expire on the repository." }
        }
        throw
    } finally { $stream.Dispose() }
}
