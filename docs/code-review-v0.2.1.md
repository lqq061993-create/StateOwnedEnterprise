# StateOwnedEnterprise 代码审查报告（v0.2.1）

| 项目 | 内容 |
| --- | --- |
| 仓库 | `lqq061993-create/StateOwnedEnterprise` |
| 审查基准 | `defe58c` — `fix(v0.2.1): eliminate InfoSectionBase/Cohtml TypeEnd CTD and harden Temp/employment/economy safety` |
| 审查对象 | 模组 v0.2.1（`mod.json` / `Mod.ModVersion`） |
| 审查方式 | 全量静态代码审查 + 纯逻辑单测实跑；**未编译、未进游戏**（审查机无 `Game.dll`） |
| 审查日期 | 2026-11-28 |

---

## 0. 结论摘要

**总评：架构分层与防御性代码的质量高于同类 CS2 代码模组的平均水平，资金主路径未发现会导致凭空复制/丢失货币的缺陷。但存在 3 个「承诺行为未实现或污染原版状态」的功能性问题，建议修复后再发版。**

- **P0（崩溃 / 存档损坏 / 资金错误）：0 项。**
  在静态审查范围内，存款/取款、四向互转、结算上缴与补贴的每一步都满足「先算钳制、再写、再校验」的守恒结构；`(int)` 强转处均有上限钳制（`TransferMath.MaxTransferPerStep = 1_900_000_000`），未发现可复现的重复入账路径。
- **P1（功能性缺陷）：3 项。**
  1. 自定义编制「跟随原版 / Auto」永远无法把编制降回原版值，私营化也不清算；
  2. 效率政策复用原版 `EfficiencyFactor.GateBypass` 枚举值，会覆写甚至永久删除游戏自身的该条效率加成；
  3. 准备金与结算周期存在三套互相矛盾的实现/文档口径（其中一套是死代码，且被单测固化）。
- **P2（鲁棒性 / 一致性 / 口径）：8 项。**
  资金守恒断言实为自证、转换路径重绑未持久化、拆除回收计入「累计上缴」、反序列化读版本不分支、兼容探针校验的不是实际调用的重载、排队转账静默丢弃、版本号五处维护、账面利润未从公司现金扣减（README 已声明为设计边界）。
- **P3（建议）：9 项。** 采样值未标注估算、`Number()` 精度、滑块 1000 粒度、手拼 JSON 的长期风险、相位排序存疑、本地化异常吞没、UIUpdate 内做结构变更等。

**合并建议：** 本报告本身可作为一个纯文档 PR 合并。P1 三项建议在下一个 patch 版本内修复，并按第 5 节的验收清单回归后再发布。

**本次审查的边界（务必与结论一起阅读）：** 审查机没有安装游戏、没有 `Game.dll`、仓库内也没有 `dist/` 产物，因此 `build.ps1`、`tests/verify_cecil.ps1`、`tests/verify_soe_components.ps1` **均未执行**。这意味着「能否编译」「引用的游戏符号是否真实存在」「进游戏是否崩溃」不在本报告的证据范围内；本报告能证明的是**源码层面的逻辑与一致性**，以及纯逻辑层的 164 条断言全部通过。

---

## 1. 审查范围与方法

**代码规模：** 根目录 6 个 `.cs` + `Components/` 8 个 + `Logic/` 5 个 + `Systems/` 9 个 + `tests/` 1 个 + `ui/src/` 6 个 TS/TSX 文件 + 3 个构建/校验脚本。

**实际执行的验证：**

```text
$ dotnet --version
8.0.427
$ node --version
v24.19.0
$ pwsh -NoProfile -File tests/run_tests.ps1
=== TransferMath ===
=== DividendMath ===
=== CompanyCashMath ===
=== FormatMoney ===

Passed: 164   Failed: 0
[exit=0]
```

**未执行**（原因：无 `C:\...\Cities Skylines II\...\Game.dll`，`dist/StateOwnedEnterprise.dll` 不存在）：

```text
build.ps1            # 需要游戏安装目录下的引用程序集
tests/verify_cecil.ps1            # 需要 dist 产物 + Colossal.Mono.Cecil
tests/verify_soe_components.ps1   # 同上
ui/ 的 webpack 构建与 ui/tools/verify-selected-section.cjs
```

**外部事实核对：** CS2 的经济「月」与昼夜循环等长——官方每周新闻与社区讨论均说明「游戏内一个日夜循环等于一个月」。这一点直接影响第 3.3 节对「30 天准备金」与结算频率的判定。

**审查方法：** 逐文件完整阅读；对资金路径做「谁加、谁减、失败如何回滚」的守恒推演；对 UI→System 的每个 Trigger 做参数来源与边界检查；对本地化键做代码引用与定义的双向比对；对存档组件做 `git log` 版本漂移核对。

---

## 2. 发现总表

| 编号 | 级别 | 摘要 | 主要位置 |
| --- | --- | --- | --- |
| P1-1 | 高 | 编制「Auto / 跟随原版」失效，且私营化不清算编制 | `Logic/CompanyCashMath.cs:130`、`Systems/SoeEmploymentSystem.cs:175`、`Systems/SoeConversionSystem.cs:419` |
| P1-2 | 高 | 复用原版 `EfficiencyFactor.GateBypass`，覆写/删除游戏自身效率条目 | `Systems/SoeEmploymentSystem.cs:502`、`Systems/SoeConversionSystem.cs:287` |
| P1-3 | 高 | 准备金三套口径并存，`ComputeReserve` 为死代码却被单测固化 | `Logic/DividendMath.cs:16`、`:33`、`tests/Soe.Tests.cs:92` |
| P2-1 | 中 | 「守恒断言」读的是自己刚写的值，无法发现并发写入 | `Systems/SoeTransferSystem.cs:143` |
| P2-2 | 中 | 互转路径的重绑未持久化；`AddResources` 未生效时不告警 | `Systems/SoeConversionSystem.cs:302`、`:316` |
| P2-3 | 中 | 拆除回收额被计入 `m_LifetimeRemitted`（应为独立口径） | `Systems/SoeCleanupSystem.cs:137` |
| P2-4 | 中 | 反序列化读取 `m_Version` 但从不分支 | 6 个组件的 `Deserialize` |
| P2-5 | 中 | 兼容探针：`HasLedgerApi` 恒真、按名字匹配、校验了错误的重载 | `Compatibility.cs:16`、`:70` |
| P2-6 | 中 | 排队转账多处早退静默丢弃余额，UI 无反馈 | `Systems/SoeTransferSystem.cs:117`、`:129`、`:148` |
| P2-7 | 中 | 版本号在 5 处独立维护，README 已落后 | `Mod.cs:14`、`mod.json`、`ui/mod.json`、`soe-panel.tsx`、`README.md:5` |
| P2-8 | 中 | 账面利润未从公司现金扣减，UI 未标注「账面资金」口径 | `Logic/DividendMath.cs:184`、`README.md` 设计边界 |
| P3-1 | 低 | 失业池采样外推值未标注「估算」 | `Systems/SoeUISystem.cs:324` |
| P3-2 | 低 | `computePermille` 用 `Number()`，与其余字符串算术不一致 | `ui/src/mods/soe-bindings.ts:226` |
| P3-3 | 低 | 滑块最小粒度 1000（小于 1000 的结果被归零） | `soe-bindings.ts:216` |
| P3-4 | 低 | 手拼 JSON 无转义（当前字段安全，扩展时脆弱） | `Systems/SoeUISystem.cs` 全文件 |
| P3-5 | 低 | `UpdateBefore<SoeCleanupSystem, SaveGameSystem>(MainLoop)` 顺序语义存疑 | `Mod.cs:39` |
| P3-6 | 低 | 本地化 `AddSource` 逐个吞异常 | `Localization.cs:Register` |
| P3-7 | 低 | 在 `UIUpdate` 内做结构变更（补组件/补 buffer） | `Systems/SoeUISystem.cs:248` |
| P3-8 | 低 | 热路径全量扫描未做性能实测 | `SoeEmploymentSystem`、`SoeCleanupSystem`、`SoeUISystem` |
| P3-9 | 低 | 核心逻辑测试覆盖不均（编制/补贴拆分/环形流水/重绑无测试） | `tests/Soe.Tests.cs` |

---

## 3. 详细发现

### P1-1 自定义编制「Auto / 跟随原版」失效，私营化也不清算

**证据链**

1. `Logic/CompanyCashMath.cs:130-144`：

```csharp
public static int ComputeEffectiveMaxWorkers(int customMaxWorkers, int vanillaMaxWorkers, int protectedCount)
{
    int target;
    if (customMaxWorkers > 0) target = min(customMaxWorkers, 500);
    else                      target = vanillaMaxWorkers < 1 ? 1 : vanillaMaxWorkers;
    return target < floor ? floor : target;
}
```

2. `Systems/SoeEmploymentSystem.cs:175-184` 每 16 帧执行：

```csharp
int effectiveMax = CompanyCashMath.ComputeEffectiveMaxWorkers(cfg.m_CustomMaxWorkers, wp.m_MaxWorkers, floorCount);
if (cfg.m_CustomMaxWorkers > 0 || wp.m_MaxWorkers < effectiveMax)   // ← 关键条件
{
    if (wp.m_MaxWorkers != effectiveMax) { wp.m_MaxWorkers = effectiveMax; ... }
}
```

3. `Systems/SoeConversionSystem.cs:419-425` 的 `SetCustomMaxWorkers` 是同一份逻辑，条件为 `if (clamped > 0 || wp.m_MaxWorkers < effective)`。

4. UI 端「Auto」按钮确实发送 0：`ui/src/mods/soe-panel.tsx:588` `trigger(GROUP, "setCustomMaxWorkers", building, 0)`，文案 `Localization.cs:252` `SOE:RESET_WORKERS = "Auto" / "跟随原版" / "跟隨原版"`。

**机制：** 当 `custom == 0` 时，函数把「原版上限」参数取成了 `wp.m_MaxWorkers`——而这个字段已经被模组自己改过。于是 0 分支原样返回当前值（再被 `protectedCount` 抬升），随后写入条件 `clamped > 0 || wp < effective` 又拒绝写入相等/更小的值。**结论：500 → 0 之后仍是 500，无法回到原版。**

**影响：**

- 玩家以为切回「跟随原版」，实际仍保持超编（可到 500），并且此后**没有任何路径能降下来**；
- 铁饭碗关闭后同样不回落：`floorCount = ironRiceBowl ? roster.Length : 0` 变化后 `effective` 降低，但条件依旧拒绝写入；
- `Revert`（`Systems/SoeConversionSystem.cs:290-296`）只移除 `SoeBuildingOwned / SoeEnterpriseEmployment / SoeProtectedEmployee`，**不恢复 `WorkProvider.m_MaxWorkers`**，私营化后建筑永久保留高位编制，形成不花钱的就业优势；
- 与「原版就业/工资平衡」直接冲突，属于玩家可感知的功能缺陷。

**建议修复：**

1. 在 `SoeEnterpriseEmployment` 上增加 `m_VanillaMaxWorkers`（转制时快照），或直接以「首次接管时的 `wp.m_MaxWorkers`」为原版基准；
2. `custom == 0` 时返回该快照，而不是当前字段；
3. 写入条件改为「目标值不同就写」（去掉大小比较）；
4. `Revert` 时把快照值写回 `WorkProvider`，再移除模组组件；
5. 组件新增字段需要升 `CurrentVersion` 并做反序列化分支（见 P2-4）。

**验收：** 新工厂 → 设 500 → Auto → `m_MaxWorkers` 回到原版；Privatize 后同样回原版；存读档后两者依旧成立。

---

### P1-2 效率政策复用原版 `EfficiencyFactor.GateBypass`

**证据链**

`Systems/SoeEmploymentSystem.cs:502-535`（节选）：

```csharp
for (int i = 0; i < buf.Length; i++)
    if (buf[i].m_Factor == EfficiencyFactor.GateBypass) { idx = i; break; }

if (enabled)
{
    if (idx >= 0) { if (Math.Abs(buf[idx].m_Efficiency - 1.15f) > 0.001f)
                        buf[idx] = new Efficiency(EfficiencyFactor.GateBypass, 1.15f); }  // 原地覆写
    else buf.Add(new Efficiency(EfficiencyFactor.GateBypass, 1.15f));
}
else if (idx >= 0) buf.RemoveAtSwapBack(idx);                                                // 直接删除
```

`Systems/SoeConversionSystem.cs:283-290` 的私营化清理也是「删除所有 GateBypass 条目」。

**影响：**

- `GateBypass` 是**原版枚举值**，游戏自身与其它模组都可能在该建筑上已有此条目，且数值不一定等于 1.15f；
- 政策开启时会把原版条目**改写**为 1.15f（丢失原语义/原数值）；
- 政策关闭或私营化时会把原版条目**直接删除**，且**不可逆**（政策再开启只会加回 1.15f，而不是原来的值）；
- 这是跨模组状态污染，也会让「关闭政策后建筑效率应恢复原样」的直觉失效。

**建议修复：** 使用模组专属的 factor 值（`EfficiencyFactor` 是 `byte` 枚举，可取一个未占用值，例如 `(EfficiencyFactor)200`），只增删该条目；不要在 `enabled` 分支里原地覆写任意既有条目。

**验收：** 给建筑手工加一条原版 `GateBypass` 条目 → 开关政策、私营化 → 该条目数量与数值始终不变；模组的 +15% 条目只在政策开启时存在且唯一。

---

### P1-3 准备金/结算周期：三套口径并存，死代码被单测固化

**证据链**

| 位置 | 实现 | 是否生效 |
| --- | --- | --- |
| `Logic/DividendMath.cs:16-30` `ComputeReserve(wage, perPeriodCost, periodsPerDay)` | `wage + perPeriodCost × periodsPerDay × 30`，注释称「30 天运营资金」 | **生产代码零调用**，仅 `tests/Soe.Tests.cs:92` 调用（`ComputeReserve(1000,100,128) == 385000`） |
| `Logic/DividendMath.cs:33` `ComputeMonthlyReserve(wage, cost)` | `max(wage, cost)`，注释称「月度准备金」 | 生效：`DividendMath.cs:188`、`:235`、`SoeConversionSystem.cs:376`、`SoeSelectedInfoSection.cs:115`、`SoeUISystem.cs:399` |
| `Localization.cs:226` / README / `mod.json` | 「余额 / 30 天准备金」/「30 天准备金」/「retain one period of operating costs」 | 三处措辞互不相同 |

**为什么这是问题：**

1. **死代码 + 反向测试构成定时炸弹。** 两套函数对同一概念给出相差 `periodsPerDay × 30`（按测试取 128 则为 **3840 倍**）的结果。若后续维护者「按注释修正」把生产路径切到 `ComputeReserve`，`ComputeMaxWithdraw = balance - reserve` 会长期为 0，玩家将**完全无法从国企账户提款**，而且现有单测会「证明」改动正确。
2. **文案与实际语义不符。** CS2 中一个昼夜循环就是一个月，`ComputeMonthlyReserve` 得到的其实是**一个经济月**的运营资金；UI 却叫「30 天」。玩家会按字面理解成「30 个月」规模的缓冲。
3. **`periodsPerDay` 这个参数没有任何调用方提供过真实取值**，`Logic/DividendMath.cs:141` 的 `FrameToDay(frameIndex, periodsPerDay, framesPerPeriod)` 同样无人调用（`SoeClock.DayAtFrame` 用的是 `TimeSystem.kTicksPerDay`）。

**建议修复：**

1. 删除 `ComputeReserve` 与 `FrameToDay`（或明确标注 `[Obsolete]` 并保留注释说明「历史口径，勿用」）；
2. 删除 `tests/Soe.Tests.cs:85-95` 中对 `ComputeReserve` 的断言，改为断言生产口径（`ComputeMonthlyReserve`）；
3. 统一措辞：UI/本地化/README/mod.json 一律使用「1 个月运营准备金（≈ 1 个模拟日）」，并删掉「30 天」；
4. 若确实想要 30 个月缓冲，就应当调整 `ComputeMonthlyReserve` 的乘数——但必须先明确经济设计意图，而不是让两套代码并存。

**验收：** `grep -rn ComputeReserve` 仅剩注释或为空；三份文档措辞一致；单测不再断言死代码。

---

### P2-1 「守恒断言」实为自证，注释承诺过强

`Systems/SoeTransferSystem.cs:143-162`：

```csharp
long before = money.money;
money.Subtract((int)step);
em.SetComponentData(city, money);
long afterMoney = em.GetComponentData<PlayerMoney>(city).money;   // 读回自己刚写的值
long actual = before - afterMoney;
```

**事实：** 在单线程、且中间没有任何其它系统写入的前提下，`actual == step` 是**恒等式**；这段代码真正能发现的只有「`Subtract` 被钳制」这一种情况（而 `ClampDeposit` 已保证不会发生）。注释写的「与其它写入者冲突」在 CS2 的系统相位模型里并不可观测——其它系统的排队写入发生在别的相位，不会在这一次读写之间出现。

**影响：** 不会吞钱（mismatch 分支用 `actual` 记国库，这点是正确的），但会给人「已有并发防护」的错误印象；将来若把这段逻辑挪到 Job 或异步上下文，防线是不存在的。

**建议：** 把注释改为「校验本次写入是否被钳制」；若要真正的并发防护，应改为「同相位内读-改-写 + 校验前置快照」，或在写前记录 `m_Unlimited`/版本号。

---

### P2-2 互转路径的重绑未持久化；`AddResources` 未生效时静默

`Systems/SoeConversionSystem.cs:299-349`：

- `ResolveBoundCompany(em, building, ref owned)`（`:508`）可能把 `owned.m_Company` 改指到新公司，但只有成功路径（`:329` / `:345`）才 `SetComponentData` 写回；
- `Compute*` 返回 false、`actual <= 0` 等早退分支会让这次重绑**丢失**（依赖 `SoeCleanupSystem` 的兜底重绑，属于二次修正而非一次正确）；
- `:316` `EconomyUtils.AddResources(Resource.Money, -(int)plan, resources)` 之后只凭 `actual <= 0` 判断「没扣动」，既不告警也不回滚（如果公司现金刚被其它系统消耗）。

**建议：** 在函数开头完成重绑并立即写回（一次写入、全程复用）；`actual != plan` 时记 Warn 并按实际值落账（与转账系统一致）。

---

### P2-3 拆除回收额被计入 `m_LifetimeRemitted`

`Systems/SoeCleanupSystem.cs:137-146`：

```csharp
treasury.m_LifetimeRemitted = TransferMath.TryAdd(treasury.m_LifetimeRemitted, amount, out long remitted) ? remitted : long.MaxValue;
```

语义应为「资产回收 / 清算」，与「利润上缴」不是一回事；流水写的是 `KindCleanup`，但报表页的「累计上缴」会因此虚高，无法与 `KindRemit` 对上。

**建议：** 新增独立累计字段（`m_LifetimeRecovered`，需升版本），或暂记入 `m_LifetimeExchangeIn` 并在 Report 页单列「拆除回收」。

---

### P2-4 反序列化读取版本但从不分支

6 个可序列化组件都遵循同一模式：

```csharp
reader.Read(out m_Version);
reader.Read(out m_Company);
...   // 无论版本号是多少，都按当前布局顺序读完全部字段
```

涉及 `Components/SoeBuildingOwned.cs:139-158`、`SoeTreasury.cs:83`、`SoeCityPolicies.cs:56`、`SoeCompanyTag.cs:39`、`SoeEnterpriseEmployment.cs:35`；`SoeRecoveryEntry.cs` 甚至没有版本字段。

**当前不是存档损坏：** `git log -- Components/` 显示这些组件自 v0.2.0（`6d33c96`）以来未被修改，0.2.0 → 0.2.1 的存档布局一致。

**风险：** 下一次在结构体中间插入字段而忘记升版本 + 不写分支，旧存档会静默错位读取（数值型字段错位不会抛异常）。建议在 `Deserialize` 里显式断言 `m_Version == CurrentVersion` 并打日志，或建立「只在尾部追加 + 版本门」的约定。

---

### P2-5 兼容探针：恒真字段、按名匹配、校验了错误的重载

- `Compatibility.cs:16` `public static bool HasLedgerApi { get; private set; } = true;`，`:70` 再次赋 `true`；全仓库**没有任何读取点**（grep 仅 2 处赋值）→ 死属性，却暗示「已校验」。
- 探针精度不一致：`HasMethod`（`Compatibility.cs:113`）用的是 `GetMethod(member, flags, null, parameterTypes, null)`，签名精确；但 `HasMember`（`:101`）只做 `methods[i].Name == member` 的名字比对。`PlayerMoney.Add` / `Subtract` / `get_money` 走的正是 `HasMember`，一旦游戏新增同名重载或改签名，探针仍会返回 true，真正的调用在运行期才炸（v0.1.2 的 `AmbiguousMatchException` 属于同一类风险）。
- 探针覆盖的重载与实际调用的重载不是同一个：`Compatibility.cs:67` 校验 `EconomyParameterData.GetWage` 的 `(int, bool)` 签名，而 `Systems/SoeEconomySystem.cs:243` 调用的是**单参** `GetWage(jobLevel)`；真正被调用的重载没有任何探针保护。

**建议：** 删除 `HasLedgerApi`；改为 `GetMethod(name, new[]{typeof(int)})` 这类精确签名查找；探针列表与实际调用点逐一对齐（建议在 `verify_cecil.ps1` 里加一条「探针清单 = 调用点清单」的自检）。

---

### P2-6 排队转账静默丢弃余额

`Systems/SoeTransferSystem.cs` 三处早退直接把 pending 清零，且没有任何 UI 可见反馈：

- `:117-120` `step <= 0`；
- `:129-133` 国库溢出（有 `Log.Warn`，但玩家不看日志）；
- `:148-152` `m_Unlimited`（有 Warn）。

玩家点「存入 100 万」后看到 pending 消失、钱没动，却不知道为什么。**建议：** 增加一次性状态字段（例如 `m_LastRefusalReason`）投射到 UI 的 toast/提示行；`CancelPending` 也区分「玩家主动取消」与「系统拒绝」。

---

### P2-7 版本号五处维护，README 已落后

| 位置 | 值 |
| --- | --- |
| `Mod.cs:14` `ModVersion` | `0.2.1` |
| `mod.json` `version` | `0.2.1` |
| `ui/mod.json` `version` | `0.2.1` |
| `ui/src/mods/soe-panel.tsx` 标题栏 | 硬编码 `v0.2.1` |
| `README.md:5` | **`0.2.0`** |

`publish.ps1` 只校验「根 `mod.json` == `ui/mod.json` == mjs 头」，不校验 `Mod.cs`、面板标题、README。**建议：** 以 `mod.json` 为唯一源，构建时生成常量/替换 UI banner；README 版本行纳入发布检查（或在 CI 里 grep 一致性）。

---

### P2-8 账面利润未从公司现金扣减（UI 口径未标注）

`Logic/DividendMath.cs:184` `balance = SafeAdd(balance, profit);` 直接把原版统计的利润计入国企账面，而公司的 `Resources[Money]` 没有任何扣减；上缴/补贴都在模组账本内部闭环，只有「存取款 / 公司与国企互转 / 最低工资补差」才会和真实货币池交互。

README 的「设计边界（货币净注入）」已经声明了这一点，属于**已知设计取舍**，不是隐藏 bug。但 UI 的「国库余额」「累计上缴」没有「账面资金」标注，玩家很容易把它当成可花的现金，进而高估自己的财政空间。

**建议：** 在 Treasury 页与 Report 页加一行「账面口径，提款才进入城市资金」的说明；若后续想做严谨口径，可在设置中提供「利润上缴时同步从公司现金扣减（实验性）」的开关。

---

## 4. 低优先级与建议（P3）

1. **失业池采样值未标注估算**（`Systems/SoeUISystem.cs:324`）：实体数 > 4096 时按 ≤2048 采样外推，但 UI 当作精确值展示。建议在数值后加「≈」或 tooltip。
2. **`computePermille` 用 `Number()`**（`ui/src/mods/soe-bindings.ts:226-232`）：文件其余部分都用十进制字符串运算以避免精度问题，这里在 > 2^53 时会丢精度（现实余额很难触达，但口径不一致）。
3. **滑块最小粒度 1000**（`soe-bindings.ts:216` 的 `if (out.length <= 3) return "0"`）：拖动滑块无法产生 < 1000 的金额（文本框仍可输入）。若想支持小额，可保留小数或在 UI 标注最小单位。
4. **手拼 JSON 无转义**（`Systems/SoeUISystem.cs` 全文件）：当前所有字段都是数值/布尔/实体 index+version，**没有注入面**；但 `AppendAmount` 已把 `long` 写成 JSON 字符串，未来若加任何用户可控字符串，必须加转义工具函数。
5. **`Mod.cs:39` `UpdateBefore<SoeCleanupSystem, SaveGameSystem>(SystemUpdatePhase.MainLoop)`**：`SaveGameSystem` 是否属于 `MainLoop` 相位需要核对；若不属于，这条排序约束可能不生效（但也不会报错）。建议改为 `UpdateAt<SoeCleanupSystem>(SystemUpdatePhase.MainLoop)`，或先确认相位归属再保留注释里的「before save」承诺。
6. **本地化注册吞异常**（`Localization.cs`）：`AddSource` 每个语言一个 try/catch 且不记录日志，缺语言时会静默回退英文。建议至少 `Log.Warn`。
7. **在 `UIUpdate` 内做结构变更**（`Systems/SoeUISystem.cs:248` 调 `EnsureInitialized`，`FlushPending` 内的 `Convert` 也会 `AddComponentData`）：主线程相位内可行，但与模拟作业的并发假设需要写进注释，或用 `EntityManager` 的同步点保护。
8. **热路径性能未实测**：`SoeEmploymentSystem` 每 16 帧 `ToEntityArray(Allocator.Temp)` 全量失业池、`SoeCleanupSystem` 每帧全量遍历 owned + tag、`SoeUISystem` 每 15 帧重建公司/流水 JSON。建议在大城（10k+ 实体）用 Profiler 记录 `SOE` 相关系统耗时，并给日志加 `ENABLE_PROFILER` 标记。
9. **测试覆盖不均**：现有 164 条断言集中在 `TransferMath / DividendMath / CompanyCashMath / FormatMoney`；`ComputeEffectiveMaxWorkers`（P1-1 的核心）、`SplitSubsidy`、环形流水覆盖、实体重绑、UI JSON 形状均无测试。建议优先补 `ComputeEffectiveMaxWorkers` 的「0 = 恢复原版」用例——它本来就能在纯逻辑层抓住 P1-1。

---

## 5. 值得肯定的设计

- **分层干净：** `Components`（纯数据）/ `Logic`（纯函数、无 Unity 依赖）/ `Systems`（编排），使核心会计逻辑可以脱离游戏做单测——本次能跑通 164 条断言就是这套分层的直接收益。
- **溢出与负数防御密集：** `TransferMath.TryAdd` / `SafeAdd` / `ClampDeposit` / `ClampWithdraw` / `WouldOverflow` / `MaxTransferPerStep = 1.9e9` / `PlayerMoneyCap = 2e9`，几乎每个加减点都有上界。
- **账本挂在建筑实体而不是公司实体**（`Components/SoeBuildingOwned.cs` 的注释说明了原因：公司会因迁出/重建/收购销毁），并用 `SoeCompanyTag` 反向缓存 + `SoeCleanupSystem` 每帧重绑，这是本模组最关键的正确性设计。
- **`ICleanupComponentData` + `Temp` 剔除防刷钱**：拆除/迁移时先回收余额再移除组件，Temp 实体直接清组件，避免复制建筑刷余额。
- **环形流水固定 256 条、UI 只输出最近 25 条**，数据结构与呈现都做了有界化。
- **JSON 只拼数值/布尔**，没有字符串拼接注入面；金额以字符串承载，规避 JS `Number` 精度问题（除 P3-2 一处）。
- **本地化键完整：** `Localization.cs` 定义了 109 个 `SOE:` 键、三语齐备；UI 侧 83 个引用键里唯一的例外是模板前缀 `LEDGER_KIND_`（由 `${kind}` 动态拼接，1..14 均有定义），**无实际缺失**。C# 侧不直接消费 `SOE:` 键（设置项用字面量），因此不存在「后端键缺失导致界面空白」的路径。
- **兼容门禁：** `Compatibility.Initialize()` 反射探针 + MVID 记录，失败时不装系统（宁可功能缺失也不带崩），思路正确（细节问题见 P2-5）。
- **发布脚本有防呆：** `publish.ps1` 校验 mjs 头部的 `Id`/`Version`，能挡住「旧 UI 配新 DLL」这类最常见的发版事故。

---

## 6. 修复优先级建议

| 顺序 | 内容 | 理由 |
| --- | --- | --- |
| 1 | P1-1 编制恢复 + 私营化清算 | 玩家可直接感知，且会永久污染存档里的 `WorkProvider` |
| 2 | P1-2 改用专属 `EfficiencyFactor` | 会不可逆地删除原版状态，影响其它模组与游戏平衡 |
| 3 | P1-3 删除死代码 + 统一「准备金」措辞 | 成本极低，能消除未来最危险的一次「按注释改坏」 |
| 4 | P2-1 / P2-2 / P2-6 | 都是资金路径的「失败分支是否可见/可回滚」，一起改最省回归成本 |
| 5 | P2-4 / P2-7 | 存档版本约定与发布一致性，属于长期工程卫生 |
| 6 | P3 批量 | 可随下一个小版本消化 |

**PR 拆分建议：** ①`fix/headcount-restore`（P1-1 + 单测）；②`fix/efficiency-factor`（P1-2）；③`chore/reserve-semantics`（P1-3 + 文档）；④`fix/transfer-failure-visibility`（P2-1/2/6）；⑤`docs/serialization-versioning`（P2-4）。

---

## 7. 进游戏验收清单（供后续回归使用）

> 以下场景**本次未执行**（无游戏环境），是从代码路径反推出的最小回归集。

1. **编制：** 新工厂 → 设 500 → Auto → 检查 `WorkProvider.m_MaxWorkers` 回到原版；再设 1 → Auto；Privatize 后检查同样回到原版。
2. **效率政策：** 手工给某工厂加一条原版 `GateBypass` 效率 → 开关「稳产增效」→ 私营化 → 该条目数量/数值不变，且模组条目只在开启时存在。
3. **资金边界：** 存款 1.9e9、存款时国库已满、取款时城市资金接近 2e9、无限资金模式、负数城市资金——确认每一步都有可见提示且账面同步。
4. **存读档：** 结算日、`pendingRemit`、`SoeRecoveryEntry`（国库满时的拆除回收）、铁饭碗花名册、编制自定义值。
5. **实体变动：** 拆除、迁移、升级（Temp）、公司迁出后新公司入驻（重绑）、私营化时国库已满（deferred 分支）。
6. **就业：** 铁饭碗员工被原版裁员后复岗；托底雇佣填满空槽；最低工资补差发放到家庭且金额 = 月薪差额（注意：CS2 一月=一昼夜）。
7. **性能：** 10k+ 实体大城，Profiler 看 `SoeEmploymentSystem` / `SoeCleanupSystem` / `SoeUISystem` 每帧耗时与 GC。
8. **三语：** en / zh-HANS / zh-HANT 全界面 + 设置页。

---

## 附录 A：证据命令

```text
$ git log --oneline -12
defe58c fix(v0.2.1): eliminate InfoSectionBase/Cohtml TypeEnd CTD ...
6d33c96 feat(v0.2.0): ...
6e57757 fix: resolve AmbiguousMatchException in Compatibility.Initialize ...
24058ad feat(v0.1.3): ...
ddb33cb Fix selected company UI crash in v0.1.2
07038db Release v0.1.1: fix UI binding and enterprise accounting
d98a2c8 feat: StateOwnedEnterprise CS2 mod with full P0/P1 fixes, ...

$ pwsh -NoProfile -File tests/run_tests.ps1
Passed: 164   Failed: 0

$ git log --oneline -- Components/
6d33c96 (v0.2.0)  ...  # 组件自 0.2.0 起未变更，故 0.2.0→0.2.1 存档布局一致

$ grep -o  'SOE:[A-Z0-9_]*' Localization.cs | sed 's/SOE://' | sort -u | wc -l   # 109（定义）
$ grep -rho 'SOE:[A-Z0-9_]*' ui/src | sed 's/SOE://' | sort -u | wc -l          #  83（UI 引用，仅 LEDGER_KIND_ 为模板前缀）
```

## 附录 B：关键位置索引

| 主题 | 位置 |
| --- | --- |
| 系统注册与排序 | `Mod.cs:22-48` |
| 兼容门禁 | `Compatibility.cs:16`、`:70`、`HasMember` 实现 |
| 存款/取款守恒 | `Systems/SoeTransferSystem.cs:110-200` |
| 公司与国企互转 | `Systems/SoeConversionSystem.cs:299-349` |
| 国库与国企互转 | `Systems/SoeConversionSystem.cs:351-390` |
| 编制写入（两处同构） | `Systems/SoeEmploymentSystem.cs:175-184`、`Systems/SoeConversionSystem.cs:419-425` |
| 编制生效算法 | `Logic/CompanyCashMath.cs:130-144` |
| 效率政策 | `Systems/SoeEmploymentSystem.cs:502-535`、`Systems/SoeConversionSystem.cs:283-290` |
| 准备金（死/活） | `Logic/DividendMath.cs:16`、`:33`、`:188`、`:235` |
| 结算主循环 | `Systems/SoeEconomySystem.cs:50-141` |
| 最低工资补差 | `Systems/SoeEconomySystem.cs:214-307` |
| 拆除回收 | `Systems/SoeCleanupSystem.cs:137-148` |
| 反序列化 | 6 个组件的 `Deserialize` |
| UI 绑定与 JSON | `Systems/SoeUISystem.cs:238-470` |
| 面板与金额解析 | `ui/src/mods/soe-panel.tsx`、`ui/src/mods/soe-bindings.ts:182-250` |

---

*本报告由自动代码审查生成，结论仅覆盖 `defe58c` 的源码状态；所有「影响」判断均基于代码路径推演，未包含游戏内实测。*
---

## 附录 C · v0.2.2 修复状态（2026-11-28）

本报告的全部 P1（3 项）与 P2（8 项）已在 `v0.2.2` 中修复，P3 按约定未处理。

| 编号 | 修复方式 | 落点 |
| --- | --- | --- |
| P1-1 编制不可恢复 | `SoeEnterpriseEmployment` 新增 `m_VanillaMaxWorkers` 快照（组件版本 1→2，旧存档读不到则记 0＝未知，保持原行为）；接管时记录原版上限，写回条件改为「值不同就写」，私营化时恢复 | `Components/SoeEnterpriseEmployment.cs`、`Systems/SoeEmploymentSystem.cs:175-184`、`Systems/SoeConversionSystem.cs:392-425`、`:290-296` |
| P1-2 复用原版枚举 | 改用模组私有因子 `(EfficiencyFactor)200`，只增删自身条目；旧存档里本模组写入的 `GateBypass`≈1.15 条目在首次应用时被认领改写 | 新增 `Systems/SoeEfficiency.cs`，`Systems/SoeEmploymentSystem.cs:502-535`、`Systems/SoeConversionSystem.cs:283-290` |
| P1-3 准备金三口径 | 删除死代码 `ComputeReserve`/`FrameToDay` 及其断言，统一为「1 个月运营准备金」（本作一昼夜＝一经济月），文案与 README/mod.json 同步 | `Logic/DividendMath.cs:33`、`Localization.cs`、`tests/Soe.Tests.cs` |
| P2-1 守恒断言 | 注释改为「回读自己刚写的组件本应恒等」，保留差额处理逻辑 | `Systems/SoeTransferSystem.cs:143-162` |
| P2-2 重绑丢失 / 静默中止 | 重绑成功后立即持久化并转移 `SoeCompanyTag`；中止时写 `KindTransferCancelled` 流水并告警 | `Systems/SoeConversionSystem.cs:302-336`、`:508` |
| P2-3 回收计入上缴 | 删除 `m_LifetimeRemitted` 累加 | `Systems/SoeCleanupSystem.cs:137-146` |
| P2-4 反序列化不分支 | 6 个组件补未知版本告警与关键字段钳制（含负余额归零、失效 `m_Building` 置空） | `Components/*.cs` |
| P2-5 兼容探针 | 删除恒真且无人读取的 `HasLedgerApi`；`PlayerMoney` 改精确签名；`GetWage` 探针改为实际调用的单参重载 | `Compatibility.cs` |
| P2-6 静默取消 | 转账早退统一走 `CancelWithNotice`，经 `transferNotice` 绑定在面板显示 | `Systems/SoeTransferSystem.cs`、`Systems/SoeUISystem.cs` |
| P2-7 版本漂移 | `Mod.ModVersion` 升 0.2.2 并由 `modVersion` 绑定驱动面板徽标；`mod.json`/`ui/mod.json`/README 同步 | `Mod.cs`、`ui/src/mods/soe-panel.tsx`、`mod.json`、`README.md` |
| P2-8 账面利润 | 报表与面板加「账面数值（非游戏内现金）」标注，资金流不变 | `Localization.cs`、`ui/src/mods/soe-panel.tsx` |

验证状态：`tests/run_tests.ps1` 159 项全通过；`build.ps1` 编译 27 个源文件通过（`dist/StateOwnedEnterprise.dll`，SHA256 `5EECFCF2…B7A7`）；`tests/verify_cecil.ps1` 34/34 游戏符号解析通过；`publish.ps1` 产出 5 个文件并已原地覆盖安装到本地 `Mods\StateOwnedEnterprise`（单一目录、无第二版本）。仍未进行游戏内实测，第 7 节的验收清单仍需人工执行。
