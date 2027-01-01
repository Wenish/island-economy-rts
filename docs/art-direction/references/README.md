# Reference pictures

The approved look, rendered by the game itself. Compare new assets and shader changes with these pictures. Render them again
after a wanted change of the style (`tools/build/art-shots.sh <dir> "<camera>" <arguments>`). Pictures 28 to 32 and 36 show subjects from before
DD-167: judge ships and effects by them, not the colour of sea and meadow.

| Picture | Camera | Arguments |
|---|---|---|
| 01-isolated-building | `38,38,6` | `--art-lab=sheet:citizen_residence` |
| 02-dense-settlement | `58,42,16` | `--scenario economy2` |
| 03-forest-and-mountain | `24,8,12` | `--art-lab=island` |
| 04-farm | `12,19,11` | `--art-lab=island` |
| 05-production-area | `120,37,14` | `--scenario chains` |
| 06-harbour | `40,18,12` | `--art-lab=island` |
| 07-complete-island | `26,20,30` | `--art-lab=island` |
| 08-zoom-12, -26, -50, -85 | `52,50,<zoom>` | `--scenario economy2` |
| 09-grid-while-building | `38,18,14` | `--art-lab=island --grid` |
| 10-all-buildings | `38,38,26` | `--art-lab=sheet` |
| 11-coast | `24,30,14` | `--art-lab=coast` |
| 12-grazing-herds | `111,106,14` | `--scenario chains` |
| 13-mountain-sites | `14,15,9` | `--art-lab=mountain` |
| 14-mountain-family | `38,38,30` | `--art-lab=peaks` |
| 15-mountain-beside-town | `34,17,18` | `--art-lab=range` |
| 16-golden-hour | `24,19,26` | `--art-lab=island --atmosphere=golden` |
| 17-sunset | `24,19,26` | `--art-lab=island --atmosphere=sunset` |
| 18-night | `24,19,26` | `--art-lab=island --atmosphere=night` |
| 19-rainy-night | `24,19,26` | `--art-lab=island --atmosphere=night,rain` |
| 20-morning-fog | `24,19,26` | `--art-lab=island --atmosphere=7,fog` |
| 21-storm | `24,19,26` | `--art-lab=island --atmosphere=14.5,storm,strike` |
| 22-city-at-night | `568,360,11` | `--scenario lategame --atmosphere=night` |
| 23-residences | `36.5,36.5,18.5` | `--art-lab=residences` |
| 24-ships | `38,38,13` | `--art-lab=ships:full` |
| 25-ship-outlines | `38,38,13` | `--art-lab=ships:silhouette` |
| 26-ship-headings | `38,38,18` | `--art-lab=ships:turned,full` |
| 27-ships-in-harbour | `32,16,13` | `--art-lab=ships:harbour,full` |
| 28-sea-battle | `39.5,39.5,10` | `--ship-shots=<dir> --art-lab=ships:battle` |
| 29-ships-before-after | `38,38,17` and `32,16,13` | Same camera before and after DD-126: formation, outlines, harbour |
| 30-water-at-the-hull | `38,38,17` | `--art-lab=ships`, before (left) and after DD-128 (right) |
| 31-ship-damage | `40,42,9.5` | `--art-lab=ships:damaged`, rows with 40 and 15 % health |
| 32-impacts | `38,38,9` | `--art-lab=impacts`, 0.05 to 1 second after the hit |
| 33-shore-walls | `20,31,16` | `--art-lab=walls` |
| 34-harbour-front | `20,32,13` | `--art-lab=harbour` |
| 35-rivers | `26,24,13` | `--art-lab=rivers` |
| 36-rivers-before-after | `29,49,10`, `26,54,8` and `45,45,34` | `--scenario economy`, before (left) and after DD-166 (right) |
| 37-regions | `60,60,115` | `--art-lab=regions --freeze` |
| 38-region-islands | `20,20,26` to `100,100,26` | `--art-lab=regions --freeze`, nine pictures arranged like the map, north on top |
| 39-default-look-before-after | `26,20,30` and `60,60,60` | `--art-lab=island` and `--map proc_isles_g7_rand_ns_4_1234_a_tl`, before (left) and after DD-167 (right), both with `--regions=off` |
| 41-waterfalls-before-after | `26,17,5` and `26,48.5,5` | `--art-lab=rivers`, before (left) and after DD-169 (right) |
| 43-water-mill-wheel | `34,23.5,5` | `--art-lab=rivers`, before (left) and after DD-175 (right) |
| 44-fire-before-after | `38,38,8` | `--art-lab=fire`, before (left) and after DD-176 (right) |
| 45-grounded-details-before-after | `26,22,8,1` and `38,37,8` | `--art-lab=rivers`, before (left) and after DD-177 (right), cut out and enlarged |
| 42-photo-moods | `--photo=46,49,2.6,40,2,48` | `--art-lab=island`, the nine moods of the photo mode (DD-170) |
| 43-sea-rocks | `38,38,30`, `--photo=45.5,32,0.9,0,-7;33,54,0.6,0,-4;59,39,0.9,0,-7;34,44,0.9,0,-7` | `--art-lab=reefs`, all kinds of rocks in the sea (DD-174) |
| 40-sea-across-the-map | `150,150,140` to `850,850,140` | `--map proc_isles_g7_rand_ns_10_1_80_lh --freeze`, nine places arranged like the map |
