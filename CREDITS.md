# Izvori asseta (svi javno dostupni)

| Asset | Autor | Izvor | Licenca | Što koristimo | Gdje u projektu |
|---|---|---|---|---|---|
| Model automobila igrača | tim (vlastiti rad) | – | – | auto kojim se vozi | `Assets/Models/car.fbx` |
| Car Kit | Kenney | https://kenney.nl/assets/car-kit | CC0 1.0 | parkirani auti u naselju i gradu | `Assets/ThirdParty/Kenney/KenneyCarKit` |
| City Kit (Suburban) | Kenney | https://kenney.nl/assets/city-kit-suburban | CC0 1.0 | kuće, drveće, žardinjere u naselju | `Assets/ThirdParty/Kenney/KenneyCitySuburban` |
| City Kit (Commercial) | Kenney | https://kenney.nl/assets/city-kit-commercial | CC0 1.0 | zgrade i neboderi u gradu | `Assets/ThirdParty/Kenney/KenneyCityCommercial` |
| City Kit (Roads) | Kenney | https://kenney.nl/assets/city-kit-roads | CC0 1.0 | ulična rasvjeta, semafor, prometni znakovi, stupovi struje, kontejneri | `Assets/ThirdParty/Kenney/KenneyCityRoads` |
| Nature Kit | Kenney | https://kenney.nl/assets/nature-kit | CC0 1.0 | drveće, grmlje, kamenje, panjevi | `Assets/ThirdParty/Kenney/KenneyNatureKit` |
| Asphalt026C | ambientCG | https://ambientcg.com/view?id=Asphalt026C | CC0 1.0 | tekstura asfalta (cesta) | `Assets/ThirdParty/ambientCG/Asphalt026C` |
| Grass004 | ambientCG | https://ambientcg.com/view?id=Grass004 | CC0 1.0 | tekstura trave (teren) | `Assets/ThirdParty/ambientCG/Grass004` |
| Ground037 | ambientCG | https://ambientcg.com/view?id=Ground037 | CC0 1.0 | tekstura zemlje (teren uz cestu) | `Assets/ThirdParty/ambientCG/Ground037` |
| Gravel022 | ambientCG | https://ambientcg.com/view?id=Gravel022 | CC0 1.0 | tekstura šljunka (bankine) | `Assets/ThirdParty/ambientCG/Gravel022` |

## Što je napravljeno u kodu (bez vanjskih datoteka)

- Teren, cesta i oznake na cesti generiraju se proceduralno u `Assets/Editor/WorldBuilder.cs`.
- Model vožnje (kinematički bicikl model) i mjenjač su vlastiti kod u `Assets/Scripts/Vehicle/`.
- Zvuk se trenutno ne koristi.

## Licence

- Licencni tekst svakog Kenney paketa nalazi se u `License.txt` unutar njegove mape.
- CC0 znači javno vlasništvo: asset smije koristiti, mijenjati i dijeliti bilo tko, i u komercijalne svrhe, bez obveze navođenja autora. Autore ipak navodimo radi transparentnosti.
- Tekst licence CC0 1.0: https://creativecommons.org/publicdomain/zero/1.0/
