# 国有企业 · State-Owned Enterprise

> Cities: Skylines II 模组 ｜ 目标构建 `1.6.4f1`（MVID `46198354D4F94D23BF327E3C085D8B92`）  
> 版本 `0.1.0` ｜ 作者：大肥鱼 × 八股鱼

---

## 一、功能特性

1. **Int64 独立国库与 1:1 城市资金互换**
   - 原版城市钱包为 `Int32` 且硬钳在 ±20 亿；本模组提供独立的 `Int64` 国库账本，并与城市资金按 1:1 实时互换。
   - 单次请求超过单帧上限（19 亿）时自动分批执行；每次存入/取出均进行写入前后回读守恒校验；取款前按原版 20 亿钱包剩余空间自动钳位并结束，避免顶满上限时卡死；无限资金模式下自动禁用互换。
2. **双入口国企转换（支持暂停时即时生效）**
   - **建筑选中面板（`SelectedInfoPanel`）**：选中任意经营性建筑或公司后，中间信息栏会直接展示国企状态、账户余额、30 天准备金、欠付与上缴比例，并支持一键「转为国企 / 转回私营」。
   - **国企主面板顶部操作栏**：在右下角国企面板的「国企」页签顶部同步展示当前选中建筑状态与一键转换兜底入口，并支持 `Alt+E` 快捷键快速开关面板（可在设置中关闭）。
   - 支持在游戏**暂停状态**下直接初始化国库与完成转换/转回操作。
3. **企业独立账户、月度结算与 30 天锁定准备金**
   - 结算周期对齐原版 `TimeSystem.kTicksPerDay`（`262,144` 帧 / 游戏日），每日按原版 `CompanyStatisticData` 结算一次。
   - **盈利期**：利润先进入企业账户 → 优先偿还历史欠付 → 按上缴比例上缴利润，且**强制锁定 30 天运营准备金**（`max(上月工资, 上月总成本)`），未超出准备金部分留存企业账户且**不记欠付**；盈利后同时逐步恢复工资倍率与生产强度。
   - **亏损期**：优先用企业账户超出准备金的可动用余额吸收亏损；净亏损与历史欠付在开启自动补亏时由国库按可用余额拨付，不足部分记入欠付，并按亏损持续期阶梯调整工资倍率与生产强度，永不强制关停企业。
4. **流水明细、跨档清理与多语言支持**
   - **最近流水**：保留最近 256 条记录，区分 `[国库]` 与 `[企业]` 账本来源；支持关闭自动上缴时先入「待上缴池」再手动确认入库。
   - **跨档与生命周期安全**：`OnGamePreload` 切档/读档时自动清理挂起队列与 UI 缓存；`SoeCleanupSystem` 自动处理租户搬迁重绑与建筑拆除后的余额并回国库。
   - **完整设置与三语本地化**：全部选项（默认上缴比例、默认工资倍率、自动上缴、自动补亏、亏损容忍期、面板快捷键、模组冲突检测）均接入 `Settings`；内置 `en-US`、`zh-HANS`、`zh-HANT` 三语词条，前端统一使用 `useLocalization()`。

---

## 二、架构与数据存储

模组采用纯 ECS + 原生 CS2 UI 绑定实现（无需 Harmony）：

| 组件 / 系统 | 挂载目标 | 职责说明 |
|-------------|----------|----------|
| `SoeTreasury` | 城市实体 | 国库余额、累计收支/上缴/补贴、待上缴池、自动上缴与自动补亏开关 |
| `SoeLedgerEntry` | 城市实体（Buffer） | 最多保留 256 条的环形流水记录 |
| `SoeBuildingOwned` | **建筑实体** | **权威企业账本**：余额、欠付、上缴比例、工资倍率、生产强度、连续亏损期数 |
| `SoeCompanyTag` | 公司实体 | 指向所属建筑的缓存标记，租户变更或移除时自动清理 |
| `SoeTreasuryInitSystem` | `GameSimulation` | 按 `Settings` 默认值初始化城市国库与流水 Buffer |
| `SoeCleanupSystem` | `GameSimulation` | 建筑拆除时将剩余资产并回国库；租户迁出/更替时重绑或解绑 |
| `SoeEconomySystem` | `GameSimulation` | 按 `262,144` 帧/日周期执行月度盈亏结算、还欠、准备金保护与上缴/补贴 |
| `SoeTransferSystem` | `GameSimulation` | 城市资金与国库 1:1 分批互换、钱包上限钳位与写入回读校验 |
| `SoeConversionSystem` | `GameSimulation` | 处理转为国企 / 转回私营队列（支持暂停时由 UI 立即冲刷执行） |
| `SoeSelectedInfoSection` | `UIUpdate` | 注入 `SelectedInfoPanel` 中间区块，展示并操作当前选中经营建筑 |
| `SoeUISystem` | `UIUpdate` | 向前端推送国库、国企列表、流水、选中建筑状态及处理前端触发事件 |

**为什么权威账本挂在建筑而非公司实体上？**  
原版模拟中公司实体会在迁出、重新初始化或收购时被销毁重建；将核心账本存储在生命周期更稳定的建筑实体上，可以在新公司入驻后自动重绑，避免国企状态静默丢失。

---

## 三、构建与验证

前置环境：Windows + Cities: Skylines II（`Game.dll` 等托管程序集）+ Roslyn `csc.exe` + Node.js 18+ + PowerShell (`pwsh`)。

### 1. 编译与打包

```powershell
# 1. 编译 C# 程序集 → dist/StateOwnedEnterprise.dll
pwsh -File build.ps1

# 2. 构建前端 UI 模块 → dist/_ui_stage/Mods/StateOwnedEnterprise/StateOwnedEnterprise.mjs
cd ui
$env:CSII_USERDATAPATH = "<仓库路径>\dist\_ui_stage"
npm install
npm run build
cd ..

# 3. 打包最终模组产物 → publish/
pwsh -File publish.ps1
```

将 `publish/` 目录下的全部文件复制到：  
`%LocalAppData%Low\Colossal Order\Cities Skylines II\Mods\StateOwnedEnterprise\`

### 2. 自动化校验

```powershell
# 纯逻辑单测（114 项断言，覆盖分批、准备金、盈利还欠、亏损补贴、溢出保护、帧日换算）
pwsh -File tests/run_tests.ps1

# ECS 组件可序列化校验（unmanaged / 非泛型 / ISerializable）
pwsh -File tests/verify_soe_components.ps1

# 游戏 API 符号解析校验（基于 Mono.Cecil 核对 Game.dll 成员签名）
pwsh -File tests/verify_cecil.ps1

# UI TypeScript 类型检查
cd ui && .\node_modules\.bin\tsc --noEmit
```

---

## 四、设计边界与已知说明

1. **货币净注入说明**：国企利润上缴入国库并取回城市资金会向原版经济注入货币。模组默认关闭「自动上缴」，关闭期间上缴额先进入「待上缴池」由玩家手动确认转入。
2. **原版预算页分类限制**：`Game.City.IncomeSource` 与 `ExpenseSource` 为固定枚举，因此模组在独立面板与建筑选中面板中提供完整的国企收支明细，不修改原版预算数组。
3. **模组兼容性检测**：默认开启 `DetectConflicts` 时，会在日志中检查 `IndustryMaster`、`PowerGridUnified` 等可能重写企业收入统计的模组并给出提示。
