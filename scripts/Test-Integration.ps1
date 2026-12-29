#requires -Version 7.0
param(
    [string]$Base = "http://localhost:8080",
    [string]$Project
)
$ErrorActionPreference = "Stop"
function Post($path, $body) {
    Invoke-RestMethod -WebSession $session "$Base/api/$path" -Method Post -ContentType application/json -Body ($body | ConvertTo-Json)
}
function Get-TruckState([int]$truckId) {
    $truck = Invoke-RestMethod -WebSession $session "$Base/api/trucks/overview" |
        ForEach-Object { $_ } | Where-Object id -eq $truckId
    if (!$truck) { throw "Veiculo nao encontrado" }
    return @{
        expectedVersion = $truck.version
        expectedStatus = $truck.status
        expectedDriverId = [int]$truck.driverId
        expectedTripId = [int]$truck.trip.id
    }
}
function New-Movement([int]$truckId) {
    return (Get-TruckState $truckId) + @{truckId=$truckId; operationId=[guid]::NewGuid()}
}
function New-TripPlan([int]$truckId, [string]$destination, $expectedReturnAt = $null) {
    return @{
        origin = "CD"
        destination = $destination
        expectedReturnAt = $expectedReturnAt
        expectedVersion = (Get-TruckState $truckId).expectedVersion
        operationId = [guid]::NewGuid()
    }
}
function Check($condition, $message) {
    if (!$condition) { throw $message }
}
for ($i = 0; $i -lt 30; $i++) {
    try {
        $state = Invoke-RestMethod -SessionVariable session "$Base/api/session"
        break
    } catch {
        if ($i -eq 29) { throw }
        Start-Sleep -Seconds 1
    }
}
Check $state.setup "O teste requer um banco descartavel sem contas."
$session.Headers["X-CSRF-TOKEN"] = $state.token
$code = $env:TRUCKYARD_TEST_SETUP_CODE
if (!$code) {
    $options = @()
    if ($Project) { $options = @("-p", $Project) }
    $code = docker compose @options exec -T web cat /app/data/first-access.txt
}
Check $code "Codigo de primeiro acesso ausente"
$password = "Tx1" + [guid]::NewGuid().ToString("N")
Post session/setup @{code=$code;username="integration";password=$password} | Out-Null
$state = Invoke-RestMethod -WebSession $session "$Base/api/session"
Check ($state.role -eq "Administrador") "Falha na autenticacao"
$session.Headers["X-CSRF-TOKEN"] = $state.token

$plate = "DEMO-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$driver = Post drivers @{name="Ana";licenseExpiresOn=[DateTime]::UtcNow.AddYears(1).ToString("yyyy-MM-dd")}
$id = (Post trucks @{plate=$plate;model="Volvo";capacityKg=500;driverId=$driver.id;status="Available";isInYard=$false}).id

try { Post trucks @{plate=$plate.Replace("-", "").ToLowerInvariant();model="Outro";status="InYard"}; throw "Placa equivalente aceita" }
catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }

Post movements/entry (New-Movement $id) | Out-Null
Check ($id -in (Invoke-RestMethod -WebSession $session "$Base/api/trucks/patio").id) "Entrada ausente"
try { Post movements/entry (New-Movement $id); throw "Entrada duplicada aceita" }
catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }
$work = Post "trucks/$id/maintenance" @{expectedVersion=(Get-TruckState $id).expectedVersion;kind="Preventiva";description="Troca de filtros";odometerKm=10000}
try { Post movements/exit (New-Movement $id); throw "Saida aceita durante manutencao" }
catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }
$done = Post "trucks/$id/maintenance/$($work.id)/finish" @{expectedVersion=(Get-TruckState $id).expectedVersion;odometerKm=10000;nextServiceKm=20000}
Check ($done.finishedAt -and $done.nextServiceKm -eq 20000) "Manutencao nao concluida"
$forecast = [DateTime]::UtcNow.AddHours(2).ToString("o")
$trip = Post "trucks/$id/trips" (New-TripPlan $id "Loja" $forecast)
Check ($null -ne $trip.expectedReturnAt) "Previsao de retorno ausente"
Invoke-RestMethod -WebSession $session "$Base/api/trucks/$id" -Method Put -ContentType application/json `
    -Body (((Get-TruckState $id) + @{status="Loading"}) | ConvertTo-Json) | Out-Null
$loaded = Invoke-RestMethod -WebSession $session "$Base/api/trucks/overview" | ForEach-Object { $_ } | Where-Object id -eq $id
Check ($loaded.driverId -eq $driver.id -and $loaded.licenseState -eq "Valid" -and $loaded.serviceState -eq "Current") "Frota incorreta"
Check ($loaded.yardSince -and $loaded.loadingSince) "Contadores de permanencia e carga ausentes"
try { Post "trucks/$id/trips" (New-TripPlan $id "Filial"); throw "Viagem duplicada aceita" }
catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }
$load = @{truckId=$id;description="Caixas";weightKg=120;expectedTripId=$trip.id;operationId=[guid]::NewGuid()}
$firstLoad = Post cargo $load
Check ((Post cargo $load).id -eq $firstLoad.id) "Reenvio duplicou a carga"
Check ((Invoke-RestMethod -WebSession $session "$Base/api/cargo/truck/$id")[0].weightKg -eq 120) "Carga ausente"
Post movements/exit (New-Movement $id) | Out-Null
Check ($id -notin (Invoke-RestMethod -WebSession $session "$Base/api/trucks/patio").id) "Saida ausente"
$history = @(Invoke-RestMethod -WebSession $session "$Base/api/movements" | ForEach-Object { $_ } | Where-Object truckId -eq $id)
Check ($history.Count -eq 2) "Historico incorreto"

$file = [IO.Path]::GetTempFileName()
try {
    [IO.File]::WriteAllText($file, "Documento de demonstracao")
    $upload = "$Base/api/nfe/upload/${id}?expectedTripId=$($trip.id)&operationId=$([guid]::NewGuid())"
    $note = Invoke-RestMethod -WebSession $session $upload -Method Post -Form @{file=Get-Item -LiteralPath $file}
    $retry = Invoke-RestMethod -WebSession $session $upload -Method Post -Form @{file=Get-Item -LiteralPath $file}
    Check ($retry.id -eq $note.id) "Reenvio duplicou a nota"
    Check ($note.tripId -eq $trip.id -and $note.truckId -eq $id) "Nota vinculada a outra entrega"

    $other = Post trucks @{plate="OUTRO-01";model="Volvo";status="InYard"}
    $route = Post "trucks/$($other.id)/trips" (New-TripPlan $other.id "Outro destino")
    [IO.File]::WriteAllText($file, "Documento da outra entrega")
    $otherNote = Invoke-RestMethod -WebSession $session "$Base/api/nfe/upload/$($other.id)?expectedTripId=$($route.id)&operationId=$([guid]::NewGuid())" -Method Post -Form @{file=Get-Item -LiteralPath $file}
    Check ($otherNote.tripId -eq $route.id -and $otherNote.id -ne $note.id) "Notas de viagens diferentes foram misturadas"
    $listed = Invoke-RestMethod -WebSession $session "$Base/api/nfe/truck/$id"
    Check ($listed.Count -eq 1 -and $note.id -in $listed.id) "Lista de notas incorreta"
    Invoke-RestMethod -WebSession $session "$Base/api/nfe/download/$($note.id)" -OutFile $file
    Check ([IO.File]::ReadAllText($file) -eq "Documento de demonstracao") "Download incorreto"

    Post movements/entry (New-Movement $id) | Out-Null
    $closed = (Invoke-RestMethod -WebSession $session "$Base/api/trucks/$id/trips")[0]
    Check ($closed.driverAtDeparture -eq "Ana") "Motorista da viagem ausente"
    Check ($closed.id -eq $trip.id -and $closed.departedAt -and $closed.completedAt) "Viagem nao concluida"
    $from = [DateTime]::UtcNow.AddDays(-1).ToString("o")
    $until = [DateTime]::UtcNow.AddDays(1).ToString("o")
    $report = Invoke-RestMethod -WebSession $session "$Base/api/dashboard/report?from=$from&until=$until"
    $row = $report.vehicles | Where-Object plate -eq $plate
    Check ($row.stays -eq 1 -and $row.loads -eq 1 -and $row.entries -eq 2 -and $row.exits -eq 1) "Periodos incorretos"
    Check ($row.returns -eq 1 -and $row.forecasts -eq 1 -and $row.lateReturns -eq 0) "Retornos incorretos"
    $dispatch = $report.dispatch
    Check ($dispatch.occupancyPercent -eq 24 -and $dispatch.loadedKg -eq 120) "Ocupacao da saida incorreta"
    Check ($dispatch.deliveries.pending -eq 1 -and $dispatch.deliveries.total -eq 1) "Carga pendente duplicada ou ausente"
    Check ($dispatch.departures[0].driverId -eq $driver.id -and $dispatch.departures[0].tripId -eq $trip.id) "Historico de saida incorreto"
    $next = Post "trucks/$id/trips" (New-TripPlan $id "Filial")
    Check ($next.id -ne $closed.id) "Nova viagem ausente"

    Post cargo @{truckId=$id;description="Paletes";weightKg=250;expectedTripId=$next.id;operationId=[guid]::NewGuid()} | Out-Null
    $truck = Invoke-RestMethod -WebSession $session "$Base/api/trucks/$id"
    Check (($truck.cargos | Where-Object description -eq "Caixas").tripId -eq $trip.id) "Carga da primeira viagem incorreta"
    Check (($truck.cargos | Where-Object description -eq "Paletes").tripId -eq $next.id) "Carga da segunda viagem incorreta"
    $notes = Invoke-RestMethod -WebSession $session "$Base/api/nfe/truck/$id"
    Check ($notes[0].tripId -eq $trip.id) "Nota da primeira viagem incorreta"
    Invoke-RestMethod -WebSession $session "$Base/api/nfe/upload/${id}?expectedTripId=$($trip.id)&operationId=$([guid]::NewGuid())" -Method Post `
        -Form @{file=Get-Item -LiteralPath $file} -SkipHttpErrorCheck -StatusCodeVariable status | Out-Null
    Check ($status -eq 409) "Envio com viagem desatualizada deveria ser recusado"

    $reason = "Entrega suspensa pelo cliente"
    Post "trucks/$id/trips/$($next.id)/cancel" @{reason=$reason;expectedVersion=$next.version} | Out-Null
    $audit = Invoke-RestMethod -WebSession $session "$Base/api/admin/audit?plate=$plate&actor=integration"
    $cancel = $audit.items | Where-Object reason -eq $reason
    Check ($cancel.tripId -eq $next.id -and $cancel.actor -eq "integration") "Cancelamento sem autoria"
    Check ($null -ne $cancel.changes.CancelledAt.after) "Horario do cancelamento ausente"
    Check ($note.fileName -in $audit.items.changes.FileName.after) "Documento sem auditoria"
    $replacement = Post "trucks/$id/trips" (New-TripPlan $id "Loja")
    Check ($replacement.id -ne $next.id) "Viagem cancelada manteve o veiculo ocupado"
} finally {
    Remove-Item -LiteralPath $file
}

Post session/logout @{} | Out-Null
Invoke-RestMethod -WebSession $session "$Base/api/dashboard" -SkipHttpErrorCheck -StatusCodeVariable status | Out-Null
Check ($status -eq 401) "Sessao ainda ativa apos logout"
