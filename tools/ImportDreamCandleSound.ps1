param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$FFmpeg
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$output = Join-Path $root 'assets/audio/dream_candle_blow.wav'
# The supplied Freesound file is 3GP/AAC despite its .wav suffix. Decode before
# trimming; preserve speed/pitch, retain only the main exhale and soften boundaries.
& $FFmpeg -hide_banner -i $Source -af 'atrim=start=1.30:end=1.84,asetpts=PTS-STARTPTS,afade=t=in:st=0:d=0.008,afade=t=out:st=0.528:d=0.012' -ac 1 -ar 44100 -c:a pcm_s16le -y $output
if ($LASTEXITCODE -ne 0) { throw 'Candle blow conversion failed.' }
Write-Output "Imported 0.54 s mono PCM16 candle blow: $output"
