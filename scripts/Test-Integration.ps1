param([string]$Base = "http://localhost:8080")
$ErrorActionPreference = "Stop"
function Post($path, $body) {
    Invoke-RestMethod "$Base/api/$path" -Method Post -ContentType application/json -Body ($body | ConvertTo-Json)
}
function Check($condition, $message) {
    if (!$condition) { throw $message }
}
for ($i = 0; $i -lt 30; $i++) {
    try { Invoke-RestMethod "$Base/api/dashboard" | Out-Null; break }
    catch { Start-Sleep -Seconds 1 }
}
$plate = "DEMO-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$id = (Post trucks @{plate=$plate;model="Volvo";driverName="Ana";status="Available";isInYard=$false}).id

Post movements/entry @{truckId=$id} | Out-Null
Check ($id -in (Invoke-RestMethod "$Base/api/trucks/patio").id) "Entrada ausente"
try { Post movements/entry @{truckId=$id}; throw "Entrada duplicada aceita" }
catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }
$trip = Post "trucks/$id/trips" @{origin="CD";destination="Loja"}
try { Post "trucks/$id/trips" @{origin="CD";destination="Filial"}; throw "Viagem duplicada aceita" }
catch { if ([int]$_.Exception.Response.StatusCode -ne 409) { throw } }
Post cargo @{truckId=$id;description="Caixas";weightKg=120} | Out-Null
Check ((Invoke-RestMethod "$Base/api/cargo/truck/$id")[0].weightKg -eq 120) "Carga ausente"
Post movements/exit @{truckId=$id} | Out-Null
Check ($id -notin (Invoke-RestMethod "$Base/api/trucks/patio").id) "Saida ausente"
$history = @(Invoke-RestMethod "$Base/api/movements" | ForEach-Object { $_ } | Where-Object truckId -eq $id)
Check ($history.Count -eq 2) "Historico incorreto"


$file = [IO.Path]::GetTempFileName()
try {
    [IO.File]::WriteAllText($file, "Documento de demonstracao")
    $curl = if ($env:OS -eq "Windows_NT") { "curl.exe" } else { "curl" }
    $reply = & $curl -fsS -F "file=@$file;filename=nota.txt" "$Base/api/nfe/upload/$id"
    if ($LASTEXITCODE) { throw "Falha no upload" }
    $note = $reply | ConvertFrom-Json
    $listed = Invoke-RestMethod "$Base/api/nfe/truck/$id"
    Check ($note.id -in $listed.id) "Nota ausente"
    & $curl -fsS "$Base/api/nfe/download/$($note.id)" -o $file
    Check (($LASTEXITCODE -eq 0) -and ([IO.File]::ReadAllText($file) -eq "Documento de demonstracao")) "Download incorreto"
} finally {
    Remove-Item -LiteralPath $file
}

Post movements/entry @{truckId=$id} | Out-Null
$closed = (Invoke-RestMethod "$Base/api/trucks/$id/trips")[0]
Check ($closed.id -eq $trip.id -and $closed.departedAt -and $closed.completedAt) "Viagem nao concluida"
$next = Post "trucks/$id/trips" @{origin="CD";destination="Filial"}
Check ($next.id -ne $closed.id) "Nova viagem ausente"

Post cargo @{truckId=$id;description="Paletes";weightKg=250} | Out-Null
$truck = Invoke-RestMethod "$Base/api/trucks/$id"
Check (($truck.cargos | Where-Object description -eq "Caixas").tripId -eq $trip.id) "Carga da primeira viagem incorreta"
Check (($truck.cargos | Where-Object description -eq "Paletes").tripId -eq $next.id) "Carga da segunda viagem incorreta"
$notes = Invoke-RestMethod "$Base/api/nfe/truck/$id"
Check ($notes[0].tripId -eq $trip.id) "Nota da primeira viagem incorreta"
$code = & $curl -sS -w "%{http_code}" -F "file=conteudo;filename=teste.txt" "$Base/api/nfe/upload/${id}?expectedTripId=$($trip.id)"
Check (($code -join "") -match "409$") "Envio para viagem encerrada deveria ser recusado"

