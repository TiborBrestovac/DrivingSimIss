# DrivingSimIss – pojednostavljena interaktivna simulacija vožnje

Seminarski rad iz kolegija *Interaktivni simulacijski sustavi*. Unity 6 (6000.6.8f1), URP, novi Input System.

## Pokretanje (prvi put)

1. Otvorite projekt u Unity Hubu (verzija **6000.6.8f1**) i pričekajte da se asseti uvezu.
2. U izborniku kliknite **DrivingSim → Build World**. Generira se scena `Assets/Scenes/DrivingWorld.unity`
   (teren 2,6×2,6 km, cesta ~5,9 km, naselje, grad, šuma, parkirani auti, vaš auto, kamera).
3. Pritisnite **Play**.

Svijet se može ponovno generirati u bilo kojem trenutku (isti seed daje isti svijet).
Veličina mape podešava se konstantama na vrhu `Assets/Editor/WorldBuilder.cs`.
Zadatak traži cestu od barem 5 km; za manju mapu (brže generiranje) npr. `TerrainSize = 1000`, `RoadRadius = 330`, `HeightRes = 513`.

## Upravljanje

| Tipka | Radnja |
|---|---|
| W / ↑ | gas |
| S / ↓ | kočnica |
| A, D / ←, → | skretanje |
| Space | ručna kočnica |
| R | rikverc ↔ naprijed (kad auto stoji) |
| T | automatski / ručni mjenjač |
| Left Shift / Left Ctrl | brzina gore / dolje (ručni mjenjač) |
| Q / E / X | lijevi / desni žmigavac / sva četiri |
| L | svjetla |
| Backspace | vrati auto na cestu |
| F1 | upute na ekranu |

## Struktura koda

| Datoteka | Uloga | Podzadatak |
|---|---|---|
| `Assets/Editor/WorldBuilder.cs` | generira teren, cestu, okoliš i scenu | 1c, 2d, 3c |
| `Scripts/Vehicle/VehicleTypes.cs` | zajednički izlaz modela (x, y, z, kutovi), mjenjač | 4 |
| `Scripts/Vehicle/KinematicCarModel.cs` | kinematički model s mjenjačem i rikvercom | 4a, 4b |
| `Scripts/Vehicle/CarController.cs` | ulaz, praćenje tla, sudari | 4, 11c |
| `Scripts/Vehicle/CarVisuals.cs` | kotači, žmigavci, svjetla | 10 |
| `Scripts/Core/RoadPath.cs` | središnja linija ceste | – |
| `Scripts/Camera/CameraRig.cs` | kamera koja prati auto | – |
| `Scripts/UI/HUD.cs` | brzinomjer (km/h i brzina mjenjača), upute za tipke (F1) | – |

Izvori asseta su u [CREDITS.md](CREDITS.md).
