# Local receiver CSV or CastMeter CSV. Windows PowerShell 5.1 / PowerShell 7.
[CmdletBinding()]
param([Parameter(Mandatory=$true,Position=0)][string[]]$Csv)
$ErrorActionPreference = 'Stop'
$Inv = [System.Globalization.CultureInfo]::InvariantCulture
function Read-P09Value([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) {throw 'Missing required numeric value'}
    $number = [double]::Parse($Value,[System.Globalization.NumberStyles]::Float,$Inv)
    if ([double]::IsNaN($number) -or [double]::IsInfinity($number)) {throw 'Invalid numeric value'}
    return $number
}
function Get-P09Rank([object[]]$Rows,[string]$Column,[double]$Fraction) {
    $samples = @($Rows | ForEach-Object {
        if ($null -ne $_.$Column -and '' -ne $_.$Column) {
            $v=Read-P09Value $_.$Column
            if ($v -ge 0) {$v}
        }
    } | Sort-Object)
    if ($samples.Length -eq 0) {return 'unknown'}
    return $samples[[int][Math]::Ceiling($Fraction*$samples.Length)-1]
}
foreach ($Path in $Csv) {
    $DataRows = @(Import-Csv -LiteralPath $Path -Encoding UTF8)
    if ($DataRows.Length -lt 1) {throw 'Empty file'}
    $Fields=$DataRows[0].PSObject.Properties.Name
    if ($Fields -contains 'interval_ms') {
        $seconds=0.0; $received=0.0; $shown=0.0; $playDropped=0; $rtcDropped=0; $gaps=0
        $knownPlay=$true; $knownReceive=$true; $knownDisplay=$true
        $detailed=($Fields -contains 'pacer_read')
        $counts=@{}
        $keys='received_n','decoded_n','pacer_read','pacer_sent','presented_n','pacer_drops','processor_drops'
        foreach ($key in $keys) {$counts[$key]=0}
        $sizes=[System.Collections.Generic.HashSet[int]]::new()
        foreach ($row in $DataRows) {
            $period=(Read-P09Value $row.interval_ms)/1000.0
            if ($period -le 0) {throw 'Invalid interval'}
            $seconds+=$period
            [void]$sizes.Add([int]$row.height)
            if ('' -eq $row.received_fps) {$knownReceive=$false} else {$received+=$period*(Read-P09Value $row.received_fps)}
            if ('' -eq $row.present_fps) {$knownDisplay=$false} else {$shown+=$period*(Read-P09Value $row.present_fps)}
            if ([string]::IsNullOrEmpty($row.playback_drops)) {$knownPlay=$false} else {$playDropped+=[int]$row.playback_drops}
            $rtcDropped+=[int]$row.drops
            $gaps+=[int]$row.freeze_500ms
            if ($detailed) {
                if ($row.renderer -ne 'paced') {$detailed=$false}
                foreach ($key in $keys) {
                    if ([string]::IsNullOrEmpty($row.$key)) {
                        if ($key -ne 'processor_drops') {$detailed=$false}
                    } else {
                        $n=Read-P09Value $row.$key
                        if ($n -lt 0) {$detailed=$false}
                        $counts[$key]+=$n
                    }
                }
            }
        }
        $pipeline='unknown'
        if ($detailed -and $knownPlay -and $counts.received_n -gt 0) {
            $loss = [Math]::Max([double]$rtcDropped,[double]($counts.received_n-$counts.decoded_n))
            $loss += [Math]::Max([double]$counts.processor_drops,[double]($counts.decoded_n-$counts.pacer_read))
            $loss += [Math]::Max([double]$counts.pacer_drops,[double]($counts.pacer_read-$counts.pacer_sent))
            $loss += [Math]::Max([double]$playDropped,[double]($counts.pacer_sent-$counts.presented_n))
            $pipeline=[Math]::Round(100.0*$loss/$counts.received_n,4)
        }
        [PSCustomObject]@{
            queueDrops=if ($detailed){$counts.pacer_drops}else{'unknown'}
            pipelineLossPct=$pipeline
            file=[IO.Path]::GetFileName($Path); seconds=[Math]::Round($seconds,2)
            heights=($sizes -join '/')
            receivedFps=if ($knownReceive){[Math]::Round($received/$seconds,3)}else{'unknown'}
            presentedFps=if ($knownDisplay){[Math]::Round($shown/$seconds,3)}else{'unknown'}
            playbackLossPct=if ($knownPlay -and $knownReceive -and $received -gt 0){[Math]::Round(100*$playDropped/$received,3)}else{'unknown'}
            rtcDropsOrJpegSkips=$rtcDropped; gapsOver500ms=$gaps
            p95JitterMs=Get-P09Rank $DataRows 'jitter_ms' 0.95
            estimatedE2EMs=Get-P09Rank $DataRows 'e2e_ms' 0.95
        }
    } elseif ($Fields -contains 'monotonic_ms') {
        foreach($group in ($DataRows | Group-Object cast,viewers)) {
            [PSCustomObject]@{
                file=[IO.Path]::GetFileName($Path); castAndViewers=$group.Name; samples=$group.Count
                p05UpdateFps=Get-P09Rank $group.Group 'update_fps' 0.05
                p95OfWindowP95Ms=Get-P09Rank $group.Group 'frame_p95_ms' 0.95
                p95GpuMs=Get-P09Rank $group.Group 'gpu_ms' 0.95
                peakThermalStatus=Get-P09Rank $group.Group 'thermal' 1
                peakRssKiB=Get-P09Rank $group.Group 'process_rss_kib' 1
            }
        }
    } else {throw 'Expected a P09 receiver export or a CastMeter CSV'}
}
