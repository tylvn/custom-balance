# 自定义平衡回调合集（Custom Balance: Revert Collection）

简体中文 | [English](README.md)

将 8 个独立的《杀戮尖塔 2》「回调」模组合并为**一个可自由配置**的模组。采用**原版卡牌 / 遗物就地 Patch**，既可作为独立模组运行，也可作为 [自定义卡牌平衡](https://steamcommunity.com/sharedfiles/filedetails/?id=3748762011)（workshop 3748762011）的无缝补丁；每个回调都能单独开关并即时生效，无需重启游戏。

- 适用游戏：Slay the Spire 2（`>= 0.115.0`）
- 技术栈：.NET 10 / Harmony
- 模组 ID：`CustomBalance`
- 不含 PCK、不新增卡牌 ID、不依赖任何前置框架

---

## 包含的回调选项

| # | 卡牌 / 遗物 | 回调效果 | 配置键 |
|---|---|---|---|
| 1 | 华美手镯 / Beautiful Bracelet | 自选 4 张牌附魔迅捷 2（原版随机 4 张） | `RevertBeautifulBracelet` |
| 2 | 图章戒指 / Signet Ring | 拾起时获得 999 金币（原版 888） | `RevertSignetRing` |
| 3 | 君王矿石 / Regalite | 每当你生成一张牌获得 2 格挡（原版每回合首次 4 格挡） | `RevertRegalite` |
| 4 | 艳丽围巾 / Brilliant Scarf | 每回合打出的第 5 张手牌免费（原版第 6 张） | `RevertBrilliantScarf` |
| 5 | 切肉刀 / Meat Cleaver · 烹饪 | 移除 2 张牌并获得 9 点最大生命（原版 5 点） | `RevertMeatCleaver` |
| 6 | 空值 / Null | 施加 2 层虚弱，升级 3 层（原版 1 / 2 层） | `RevertNull` |
| 7 | 同步 / Synchronize | 可选择历史回调版本（见下表） | `RevertSynchronize` |
| 8 | 哇 交响乐 / Wah Symphony | 伤害重新计入「哇」「啾」「叽」三类牌 | `RevertWahSymphony` |
| 9 | 重复射击 / Repeat Shot | 每箭 15 点伤害，升级 20 点（原版 13 / 16） | `RevertRepeatShot` |
| 10 | 旋律射击 / Melodic Shot | 升级改为伤害 +1（12→13）且耗能降为 0（原版 14 伤害 / 1 费） | `RevertMelodicShot` |

`SynchronizeCallbackVersion`（仅在 `RevertSynchronize` 开启时生效）：

- `V0_110`（默认）— 每种球灵获得 2（升级 3）点集中，无消耗
- `V0_104` — 每种球灵获得 2 点集中，消耗；升级移除消耗
- `Vanilla` — 每种球灵获得 1（升级 2）点集中，无消耗

10 个开关默认全部**开启**，效果等同于同时订阅 8 个上游回调模组。

---

## 与「自定义卡牌平衡」无缝衔接

启动时会自动检测 `CustomCardBalance` 是否已加载：

- **补丁模式（已安装 CCB）**：在 CCB 共享的「平衡调整」面板中新增第三个 **「回调选项」** 页签，沿用完全一致的配色、字体、布局与操作逻辑。点击「取消」或「保存并退出」会关闭共享面板并退回主菜单，无需再找独立设置窗口。
- **独立模式（未安装 CCB）**：同一个面板通过主菜单「回调选项」按钮或设置页入口打开。
- 本模组**不设置任何快捷键**；游戏原版 F2（反馈）与「自定义卡牌平衡」的 F1/F3 快捷键均保持原样。

多人对局进行中会锁定设置按钮并给出提示（模组标记为 `affects_gameplay: true`）。

### 配置文件

```
%AppData%/SlayTheSpire2/mod_configs/CustomBalance.cfg
```

采用与 BaseLib 兼容的 `Dictionary<string, string>` JSON 格式；游戏内面板与手动修改共用同一文件（最多 250 ms 内刷新）。首次启动时会自动导入旧版 `FoolRevert.cfg` 与 `SynchronizeRevert.cfg` 中的开关及 `CallbackVersion`。

---

## 为什么采用原版就地 Patch？

所有回调均通过 Harmony 修改原版 `CardModel` / `RelicModel`、动态变量与关键词来源，不新增重复卡牌、不禁用原版内容，因此存档、图鉴、统计与成就记录保持完好。全部 **17 种游戏语言**的回调文本内嵌于 `src/Descriptions.g.cs`，由可开关的 `LocTable.GetRawText` 后缀 Patch 提供（不跳过其它模组的前缀）；关闭开关后立即回退到原版文本，无需额外语言包 PCK。

---

## 安装

1. 在 Steam 创意工坊订阅：<https://steamcommunity.com/sharedfiles/filedetails/?id=3867090335>；或
2. 从源码构建（见下），将 `CustomBalance.dll` 与 `CustomBalance.json` 复制到：
   ```
   <Slay the Spire 2>/mods/CustomBalance/
   ```

无论是否安装「自定义卡牌平衡」均可运行，不声明强制创意工坊依赖。本模组保留 Harmony 的 Patch 链与原地动态变量，因此 StatTheRelics、RelicLedger、RelicTracker、RelicCues、RandomForeseer 等遗物统计 / 预测模组可正常读取回调后的数值与钩子。

---

## 从源码构建

`build.py` 使用 Roslyn 针对游戏自带程序集（`sts2.dll`、`0Harmony.dll`、`GodotSharp.dll`）与 .NET 10 参考程序集编译，首次运行会自动下载编译工具链。

```bash
# 游戏不在默认路径时设置 STS2_GAME_DIR
python build.py --no-install                 # 仅编译
python build.py                              # 编译并安装到 mods/CustomBalance
python build.py --stage-workshop             # 同时刷新 workshop/content/
```

从上游仓库重新生成 17 语言描述表：

```bash
python tools/generate_descriptions.py --repos-dir <包含 8 个上游仓库的目录>
```

### 静态验证

`work/run_verify.py`（开发辅助脚本，不包含在工坊发布内容中）基于真实游戏 DLL 与已安装的 `CustomCardBalance.dll`，反射检查所有 Harmony 目标类型、方法、字段及 Patch 参数签名。

---

## 上游同步机制

8 个上游仓库是平衡数值与本地化文本的权威来源：

- [beautiful-bracelet-revert](https://github.com/tylvn/beautiful-bracelet-revert)
- [signet-ring-revert](https://github.com/tylvn/signet-ring-revert)
- [regalite-revert](https://github.com/tylvn/regalite-revert)
- [brilliant-scarf-revert](https://github.com/tylvn/brilliant-scarf-revert)
- [meat-cleaver-revert](https://github.com/tylvn/meat-cleaver-revert)
- [null-revert](https://github.com/tylvn/null-revert)
- [synchronize-revert](https://github.com/tylvn/synchronize-revert)
- [fool-revert](https://github.com/tylvn/fool-revert)

`tools/upstream.json` 将每个上游常量 / 描述文件映射到本仓库对应位置。`tools/sync_upstream.py` 解析各上游最新提交 SHA、拉取或读取源码、提取映射值、重新生成 `src/Descriptions.g.cs`、安全应用数值常量更新，并写入 `.upstream-state.json` 与差异报告。GitHub Actions（`.github/workflows/sync-upstream.yml`）每日自动检查并在发现上游更新时创建 Pull Request；`.github/workflows/validate.yml` 在每次推送和 PR 时校验清单一致性。

本地运行：

```bash
python tools/sync_upstream.py --check    # 仅报告差异，存在漂移时退出码 1
python tools/sync_upstream.py --apply    # 更新常量、描述表与状态文件
```

---

## 仓库结构

```
CustomBalance.json                  # 游戏模组清单
build.py                            # Roslyn 编译 / 安装 / 工坊暂存
src/
  ModEntry.cs                       # 模组入口与 Patch 安装
  Config.cs                         # 统一配置 + 可选 BaseLib 桥接
  RevertIds.cs                      # 开关键、面板文案、同步版本枚举
  Descriptions.g.cs                 # 自动生成的 17 语言回调文本
  LocalizationGuard.cs              # 可开关的 LocTable.GetRawText Patch
  MelodyTokenBridge.cs              # 与 Fool Melody Replacer 的本地化兼容桥接
  Reverts/                          # 8 个上游回调实现
  UI/                               # 共享面板、CCB 页签桥接、独立入口
tools/
  generate_descriptions.py          # 描述表生成器
  sync_upstream.py                  # 上游变更检测与同步
  upstream.json                     # 上游 → 本仓库映射清单
.github/workflows/                  # 上游同步与校验
workshop/                           # Steam 创意工坊上传工作区
```

---

## 致谢

由上述 8 个 `tylvn/*-revert` 仓库合并而来；与 Custom Card Balance 的集成基于其公开发布的 `CustomCardBalance.dll` 接口。各上游回调作者保留对应署名。
