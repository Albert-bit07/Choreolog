param([string]$Binary = "$PSScriptRoot/../../build/windows-msvc/cpp-runtime/Debug",
      [ValidateSet("legacy","transition")][string]$Engine = "transition")
$ErrorActionPreference = "Stop"
$dir = "$PSScriptRoot/../../results/demo"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
python "$PSScriptRoot/elections.py" $Binary $Engine |
    Tee-Object -FilePath "$dir/$([DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ'))-$PID.jsonl"
exit $LASTEXITCODE
