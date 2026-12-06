# 第三方来源与权利说明

MHWs Local Tools 由玩家独立开发，与 CAPCOM 无隶属或合作关系。《怪物猎人：荒野》的相关商标、武器图标、游戏内名称与说明等素材的权利归 CAPCOM 或相应权利人。

## 游戏素材与图鉴

- **武器图标**。程序内的 14 种武器类型图标取自卡普空的《怪物猎人：荒野》武器介绍页。卡普空的二次创作指南明确将直接使用、转用或加工官方素材排除在其适用范围之外。[卡普空武器介绍](https://www.monsterhunter.com/wilds/en-us/hunting/weapon/) · [逐项图标来源](assets/sources/weapon-sources.json) · [卡普空二次创作指南](https://www.capcom-games.com/ja-jp/fan-content-guidelines/)
- **装备、护石与装饰珠**。中文名称、等级、孔位等资料参考 Monster Hunter Wilds Database（MHDB）及游戏枚举。防具极限强化和巨戟龙武器词条的补充依据列在源码目录的配装图鉴来源记录中。[MHDB 接口文档](https://docs.wilds.mhdb.io/) · [游戏枚举对照](https://github.com/kvasszn/ree-save-editor/blob/main/assets/mhwilds/enumsmhwilds.json) · [配装图鉴来源](assets/sources/planner-catalog.json)
- **游戏内技能原文**。简体中文技能说明、各等级效果与套装发动条件取自 LartTyler 维护的 MHDB 游戏数据提取工程。该工程标示 GPL-3.0。项目可核实的资料中，尚无权利人对这些游戏原文和上述官方图标随本软件再分发的单独授权记录。[技能文本原始版本](https://github.com/LartTyler/mhdb-wilds-data/blob/c50a1eb892f4a1ad9bb35c147801658804be2cc2/output/merged/Skill.json) · [提取工程许可证](https://github.com/LartTyler/mhdb-wilds-data/blob/c50a1eb892f4a1ad9bb35c147801658804be2cc2/LICENSE) · [中文字段来源](assets/sources/skill-effects.json)

## 存档格式与护石评分

- **存档格式**。存档容器和字段编码参考 kvasszn 的 REE Save Editor（GPL-3.0）。鉴定护石字段参考 zamcoder 的 Bulk Sell Equipment（MIT，© 2026 zamcoder）。[REE Save Editor 格式参考](https://github.com/kvasszn/ree-save-editor/tree/main/src/save) · [GPL-3.0 许可原文](https://github.com/kvasszn/ree-save-editor/blob/main/LICENSE) · [Bulk Sell Equipment 字段参考](https://github.com/zamcoder/bulk-sell-equipment-mhwilds/blob/main/src/reframework/autorun/BulkSell/game.lua) · [MIT 许可原文](https://github.com/zamcoder/bulk-sell-equipment-mhwilds/blob/main/LICENSE)
- **评分与玩法**。护石等效分的权重参考「这是一只ZY」的视频，护石池参考其查询器。程序用选定的技能计算分数。武器流派中的部分技能选择参考了 Game8 的大剑、弓玩法说明。[护石机制分析与刷取建议](https://www.bilibili.com/video/BV12gbYzdEnR/?t=170) · [护石池查询器](https://shadowingszy.com/mhws-charm/) · [Game8 大剑说明](https://game8.jp/mhwilds/684155) · [Game8 弓技能说明](https://game8.jp/mhwilds/672360)
