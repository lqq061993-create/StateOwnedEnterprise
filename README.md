# 国有企业 · State-Owned Enterprise

> Cities: Skylines II 模组 ｜ 目标构建 `1.6.4f1`（MVID `46198354D4F94D23BF327E3C085D8B92`）  
> 版本 `0.2.2` ｜ 作者：大肥鱼 × 八股鱼

---

## 一、功能特性

1. **三方账户炫彩进度条互转（城市资金 ↔ 国库 ↔ 国企账户 ↔ 公司原版现金）**
   - 全部三组 1:1 互转均支持**炫彩渐变进度条按比例拖动（0%–100%）**与**精确填写数额**双向联动，支持 `Int64` 大整数精度。
   - 城市资金 ↔ 国库自动按单帧上限（19 亿）分批并受原版 20 亿钱包上限保护；国企账户提取入库强制锁定 1 个月运营准备金（本作中一个昼夜循环即一个经济月）；公司原版现金（`Resources[Resource.Money]`）与国企账户支持 1:1 实时互转。
2. **美化放大右上角面板 + 左上角对齐入口 + 闪退修复**
   - 左上角 `GameTopLeft` 原生 `FloatingButton` 与原版图标对齐；主面板升级为 `560px` 深空玻璃拟态 + 顶部 4 格 KPI 仪表盘，默认置于屏幕**右上角**（不遮挡左上角建筑选中面板），全程 `flex` 布局零 Coherent 警告。
   - 所有 UI 触发操作统一经队列在 `UIUpdate` 阶段安全冲刷（绝不在 Cohtml 回调栈内修改 ECS 结构），建筑选中面板全扁平字段写出且单行单焦点按钮，杜绝 `TypeEnd` 崩溃与焦点树冲突。
3. **国企专用政策（6 条全城生效）与最低薪资保障**
   - **铁饭碗全员保障**：锁定在职国企员工禁止开除（除非自然死亡或转为私企），阻止原版 `MovingAway` 破产清退并冻结亏损降薪；
   - **失业人口托底雇佣**：编制有空缺时自动吸纳全城符合条件的本地失业人口入职；
   - **最低薪资托底发放**：支持自定义最低月薪标准（`0–10,000`，默认 `2,500`），每期结算按原版 `EconomyParameterData.GetWage` 核算差额，真实发放进员工家庭资金并记入「工资补差」流水；
   - **稳产增效激励**：全城国企 `+15%` 原版 `Efficiency` 效率加成，结算扣 `5%` 正利润；
   - **民生保供让利**：实际利润上缴比例下调 20 个百分点；
   - **国库运营现金纾困**：公司原版现金低于月运营成本 50% 时自动从国企/国库补足。
4. **自定义员工编制与月度结算**
   - 每家国企均可在面板自定义目标员工编制（`1–500` 或跟随原版），受保护在职人数作为编制下限永不裁员。
   - 每个模拟日（`262,144` 帧）按原版 `CompanyStatisticData` 的最新可用预估结算一次。同一天重复读档时，使用存档中的结算日期防止重复入账。
   - **盈利期**先将利润计入企业账户，锁定按上期总成本计算的运营准备金，超额部分优先偿还欠付，再按比例上缴。总成本包含工资、租金、采购、税和公用服务费。
   - **亏损期**先用超过准备金的余额吸收亏损。开启自动补亏时，国库按可用余额拨付，仍无法覆盖的部分记为欠付。超过设定容忍期后在企业列表显示持续亏损提示。
4. **流水明细、跨档清理与多语言支持**
   - **最近流水**：保留最近 256 条记录，区分 `[国库]` 与 `[企业]` 账本来源；支持关闭自动上缴时先入「待上缴池」再手动确认入库。
   - **读档、租户与拆除**：切换存档时清除挂起操作和面板缓存。租户更换时账本随建筑保留。拆除余额转入国库，国库满额时将余额存入待回收记录。
   - **完整设置与三语本地化**：全部选项（默认上缴比例、默认工资倍率、自动上缴、自动补亏、亏损容忍期、面板快捷键、模组冲突检测）均接入 `Settings`；内置 `en-US`、`zh-HANS`、`zh-HANT` 三语词条，前端统一使用 `useLocalization()`。

---

## 二、架构与数据存储

模组采用纯 ECS + 原生 CS2 UI 绑定实现（无需 Harmony）：

| 组件 / 系统 | 挂载目标 | 职责说明 |
|-------------|----------|----------|
| `SoeTreasury` | 城市实体 | 国库余额、累计收支/上缴/补贴、待上缴池、自动上缴与自动补亏开关 |
| `SoeLedgerEntry` | 城市实体（Buffer） | 最多保留 256 条的环形流水记录 |
| `SoeRecoveryEntry` | 城市实体（Buffer） | 国库满额时保存建筑拆除后的待回收余额 |
| `SoeBuildingOwned` | **建筑实体** | **权威企业账本**：余额、欠付、上缴比例、工资倍率、生产强度、连续亏损期数 |
| `SoeCompanyTag` | 公司实体 | 指向所属建筑的缓存标记，租户变更或移除时自动清理 |
| `SoeTreasuryInitSystem` | `GameSimulation` | 按 `Settings` 默认值初始化城市国库与流水 Buffer |
| `SoeCleanupSystem` | `MainLoop`，在存档前运行 | 回收拆除余额并维护租户绑定 |
| `SoeEconomySystem` | `GameSimulation` | 按 `262,144` 帧/日周期执行月度盈亏结算、还欠、准备金保护与上缴/补贴 |
| `SoeTransferSystem` | `GameSimulation` | 城市资金与国库 1:1 分批互换、钱包上限钳位与写入回读校验 |
| `SoeConversionSystem` | `GameSimulation` | 处理转为国企 / 转回私营队列（支持暂停时由 UI 立即冲刷执行） |
| `SoeSelectedInfoSection` | `SelectedInfoUISystem` | 在选中面板中展示并操作当前经营建筑 |
| `SoeUISystem` | `UIUpdate` | 向前端推送国库、国企列表、流水、选中建筑状态及处理前端触发事件 |

**为什么权威账本挂在建筑而非公司实体上？**  
原版模拟中公司实体会在迁出、重新初始化或收购时被销毁重建；将核心账本存储在生命周期更稳定的建筑实体上，可以在新公司入驻后自动重绑，避免国企状态静默丢失。

---

## 三、安装、构建与验证

从 [GitHub Releases](https://github.com/lqq061993-create/StateOwnedEnterprise/releases) 下载 ZIP。退出游戏，把压缩包内的 `StateOwnedEnterprise` 文件夹解压到 `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods`。

### 1. 从源码构建

需要 Windows、Cities: Skylines II、.NET 8 SDK、Node.js 18+ 和 PowerShell 7。

```powershell
# 将路径改为本机的游戏安装目录
$env:CSII_GAMEPATH = 'C:\Games\Cities Skylines II'
pwsh -File build.ps1

# 将 UI 产物写到构建目录
$env:CSII_USERDATAPATH = Join-Path (Get-Location) 'dist\_ui_stage'
Push-Location ui
npm ci
npm run build
Pop-Location

# 最终文件写入 publish/
pwsh -File publish.ps1
```

手动安装源码构建版本时，将 `publish/` 内的文件复制到 `Mods\StateOwnedEnterprise`。

### 2. 自动化校验

```powershell
# 纯逻辑单测，覆盖金额解析、分批、准备金、还欠、补贴、溢出和日期
pwsh -File tests/run_tests.ps1

# ECS 组件可序列化校验（unmanaged / 非泛型 / ISerializable）
pwsh -File tests/verify_soe_components.ps1

# 核对游戏 API 与 UI 金额绑定
pwsh -File tests/verify_cecil.ps1

# UI TypeScript 类型检查
Push-Location ui
.\node_modules\.bin\tsc --noEmit
Pop-Location

# 构建 UI 后，用本机游戏的实际导出表离线检查公司面板
$gameUi = Join-Path $env:CSII_GAMEPATH 'Cities2_Data\Content\Game\UI\index.js'
node ui/tools/verify-selected-section.cjs $gameUi
```

---

## 四、设计边界与已知说明

1. **货币净注入说明**：国企利润上缴入国库并取回城市资金会向原版经济注入货币。模组默认关闭「自动上缴」，关闭期间上缴额先进入「待上缴池」由玩家手动确认转入。
2. **原版预算页分类限制**：`Game.City.IncomeSource` 与 `ExpenseSource` 为固定枚举，因此模组在独立面板与建筑选中面板中提供完整的国企收支明细，不修改原版预算数组。
3. **模组兼容性检测**：默认开启 `DetectConflicts` 时，会在日志中检查 `IndustryMaster`、`PowerGridUnified` 等可能重写企业收入统计的模组并给出提示。
4. **账面经营指标**：工资倍率、生产强度和岗位保障是模组内的账面指标。实际工资、生产和岗位由原版模拟系统计算。
