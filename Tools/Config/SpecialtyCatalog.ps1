function Read-BattleSpecialties {
    param([string]$JsonDir, [object[]]$Heroes)

    $path = Resolve-NamePath -Path (Join-Path $JsonDir 'battle_battlespecialties.json')
    $json = [IO.File]::ReadAllText($path)
    # Keep the array as a property so an empty array and null rows survive PowerShell enumeration.
    $table = ConvertFrom-Json -InputObject ('{"rows":' + $json + '}')
    if ($table.rows -isnot [array]) { throw 'Battle specialties must be an array.' }

    $heroIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($hero in $Heroes) { [void]$heroIds.Add($hero.id) }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $maximums = [ordered]@{
        attackPercentBp = 10000; healthPercentBp = 10000; defensePercentBp = 10000; speedFlat = 1000
        critChanceBp = 10000; effectivenessBp = 100000; effectResistanceBp = 100000; critDamageBp = 35000
    }
    foreach ($row in $table.rows) {
        $id = $row.heroId
        if ($id -isnot [string] -or -not $heroIds.Contains($id) -or -not $seen.Add($id)) {
            throw "Battle specialty must reference a unique known hero: $id."
        }
        foreach ($field in @('critChanceBp', 'effectivenessBp', 'effectResistanceBp', 'critDamageBp')) {
            if ($null -eq $row.PSObject.Properties[$field]) {
                $row | Add-Member -NotePropertyName $field -NotePropertyValue 0
            }
        }
        foreach ($field in $maximums.Keys) {
            $value = $row.$field
            if (($value -isnot [int] -and $value -isnot [long]) -or $value -lt 0 -or $value -gt $maximums[$field]) {
                throw "Invalid battle specialty ${field} for $id."
            }
        }
        $row
    }
}

