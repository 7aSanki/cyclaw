# Koganei town data

The streets, houses and parks around the courses come from open map data (Google Maps content may not be copied into a game).

| File | What it does |
|---|---|
| `fetch_gsi.py` | Downloads building outlines: 国土地理院ベクトルタイル (Geospatial Information Authority of Japan). Run it in an empty folder; writes `gsi.json`. |
| `overpass_query.txt` | Overpass query for streets, car parks, parks, trees; save the answer as `osm.json` in the same folder. © OpenStreetMap contributors, ODbL. |
| `build_town.py <folder> koganei_town.txt` | Cleans both into `koganei_town.txt` (Unity x/z metres). |
| `main_roads.py <folder> koganei_main_roads.txt` | Centre lines of the main roads from edge to edge and the real signalled junctions. Used for asphalt, traffic and lights. |
| `facade_atlas.py <Assets/Art/Map/Textures>` | House fronts and night lights. |
| `shop_art.py <Assets/Art/Map/Shops>` | Signs and windows of the two shops, ground texture. |

*Cyclaw > Polish Koganei Scene* puts the town on the terrain and bakes `Assets/Art/Map/Generated/koganei_town_baked.txt`; `KoganeiTown` builds the meshes when the game starts.

**Credit line** (shown on the title screen, keep it): 地図データ：国土地理院ベクトルタイル / © OpenStreetMap contributors
