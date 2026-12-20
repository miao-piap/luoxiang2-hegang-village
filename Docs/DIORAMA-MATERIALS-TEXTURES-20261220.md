# 建模材质纹理 + 城市素材包（2026-12-20）

## 材质纹理（街道/村庄统一）
- 问题：建模场景全是纯色 Standard 材质，塑料/方块感。
- 做法：程序化可平铺细节纹理 14 张（砖、灰泥、混凝土、瓦、石板、
  人行道、沥青、土、木、布、叶、干草、金属、陶），
  `Tools/diorama/make_diorama_textures.py` 可重跑；
  `Assets/_Project/Art3D/Diorama/Shaders/DioramaTriplanar.shader`
  世界坐标三平面投影，合并网格无可用 UV 也能保持真实尺度，
  大墙小道具砖缝/瓦片大小一致、不拉伸。
- 接线：`DioramaStreetBuilder.ApplyDioramaTexture` 按材质名映射
  纹理/尺度/强度/光滑度/金属度，街道与村庄共用；玻璃/水高光滑，
  金属/铜铃/金边带金属度，其余哑光。底色仍是原降饱和暖色分级，
  纹理只做明暗调制，风格不漂移。
- 验证：副本工程重建场景截图亲眼看过——牌坊瓦顶、木梁、石板地、
  砖前景、沥青/人行道都有纹理；街道墙面灰泥纹理偏 subtle。
  截图 `shots/diorama_village_gate.png`、
  `shots/diorama_village_street_single_hero.png`。
- 残留：石狮仍方块（几何问题非材质）、屋顶面偏大；真机/APK 待复验。

## 城市素材包（合法下载 + 修改）
- 用户看中的 LudicArts《City - Game Tileset》是付费包
  （itch.io 标价 USD 10.50，2026-12-20 实查），项目规矩不花钱，
  未下载、未用预览图冒充素材。
- 合法替代底包：Kenney《Platformer Art Buildings》CC0，
  官网 kenney.nl 下载，98 张建筑 tile + license.txt 存
  `Assets/_Project/Art2D/ThirdParty/KenneyPlatformerBuildings/`。
- 修改：`Tools/diorama/modify_city_tileset.py` 做与建模场景一致的
  黄昏分级（降饱和 25% + 暖色）+ 细颗粒，产物
  `Assets/_Project/Art2D/CityTilesetModified/`（98 张），
  预览 `shots/city_tileset_modified_preview.png`。
- 如实评估：该包是扁平卡通风，与手绘人物/建模场景不搭，
  只适合做地图底稿/占位参考，未替换主场景；五张地图仍靠
  建模 2.5D 场景覆盖。要手绘城市风只能付费买 LudicArts
  或继续建模+纹理路线。
