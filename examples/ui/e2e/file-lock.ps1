# Pomocnik testów e2e (upload-problems.spec.ts): trzyma plik otwarty w zadanym trybie, dopóki nie dostanie linii na stdin.
#   Exclusive – dostęp do odczytu i zapisu bez udostępniania (FileShare.None): nikt inny pliku nie odczyta.
#   Office    – dostęp do odczytu i zapisu z udostępnianiem odczytu (FileShare.Read): tak Word i Excel trzymają
#               otwarty dokument (sprawdzone na Word/Excel 16: inny proces odczyta plik, jeśli sam udostępnia odczyt i zapis).
# Po otwarciu wypisuje LOCKED; po odebraniu dowolnej linii zamyka plik i kończy pracę.
param(
  [Parameter(Mandatory = $true)][string]$Path,
  [ValidateSet('Exclusive', 'Office')][string]$Mode = 'Exclusive'
)

$share = if ($Mode -eq 'Office') { [IO.FileShare]::Read } else { [IO.FileShare]::None }
$stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, $share)
try {
  [Console]::Out.WriteLine('LOCKED')
  [Console]::Out.Flush()
  [void][Console]::In.ReadLine()
}
finally {
  $stream.Close()
}
