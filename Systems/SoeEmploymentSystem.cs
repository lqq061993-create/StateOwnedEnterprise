using System;
using Colossal.Serialization.Entities;
using Game;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    /// <summary>
    /// 国企就业与铁饭碗系统（纯 ECS，运行于 WorkProviderSystem 之前）：
    /// 1. 强制执行自定义员工编制（WorkProvider.m_MaxWorkers >= max(自定义编制, 受保护在职人数)）；
    /// 2. 铁饭碗保护：已入职国企的在职员工不会被开除（仅自然死亡/删除或转为私企才移出）；
    ///    若国企公司被标记 MovingAway 则立即移除以防破产清退；
    /// 3. 失业人口托底雇佣：编制有空缺时自动从全城吸纳本地可就业失业人口入职；
    /// 4. 稳产增效激励政策：为国企建筑写入/清理原版 Efficiency 加成。
    /// </summary>
    [Preserve]
    [UpdateBefore(typeof(WorkProviderSystem))]
    public partial class SoeEmploymentSystem : GameSystemBase
    {
        private const int RunIntervalFrames = 16;
        private const int MaxHiresPerCompanyPerPass = 8;
        private const int MaxCandidatesScanPerPass = 256;

        private CitySystem m_CitySystem;
        private EntityQuery m_OwnedQuery;
        private EntityQuery m_UnemployedQuery;
        private int m_FrameCounter;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_OwnedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<SoeBuildingOwned>(), ComponentType.ReadOnly<Building>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            m_UnemployedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Citizen>(), ComponentType.ReadOnly<HouseholdMember>() },
                None = new[]
                {
                    ComponentType.ReadOnly<Worker>(),
                    ComponentType.ReadOnly<Game.Citizens.Student>(),
                    ComponentType.ReadOnly<Deleted>(),
                    ComponentType.ReadOnly<Temp>(),
                },
            });
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_FrameCounter = 0;
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (m_FrameCounter > 0)
            {
                m_FrameCounter--;
                return;
            }
            m_FrameCounter = RunIntervalFrames;

            Entity city = m_CitySystem.City;
            EntityManager em = EntityManager;
            if (city == Entity.Null || !em.Exists(city) || !em.HasComponent<SoeTreasury>(city)) return;

            SoeCityPolicies policies = em.HasComponent<SoeCityPolicies>(city)
                ? em.GetComponentData<SoeCityPolicies>(city)
                : SoeCityPolicies.CreateDefault();

            bool ironRiceBowl = policies.Has(SoeCityPolicies.FlagIronRiceBowl);
            bool hireUnemployed = policies.Has(SoeCityPolicies.FlagHireUnemployed);
            bool efficiencyBoost = policies.Has(SoeCityPolicies.FlagEfficiencyBoost);

            using NativeArray<Entity> buildings = m_OwnedQuery.ToEntityArray(Allocator.Temp);
            if (buildings.Length == 0) return;

            NativeArray<Entity> unemployedPool = default;
            int poolCursor = 0;
            int scanBudget = MaxCandidatesScanPerPass;
            bool poolCreated = false;

            try
            {
                for (int i = 0; i < buildings.Length; i++)
                {
                    Entity building = buildings[i];
                    if (!em.Exists(building) || em.HasComponent<Deleted>(building)
                        || em.HasComponent<Destroyed>(building) || em.HasComponent<Temp>(building))
                        continue;

                    ApplyEfficiencyPolicy(em, building, efficiencyBoost);

                    SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);
                    Entity company = owned.m_Company;
                    if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity prop)
                        || prop != building || em.HasComponent<Temp>(company))
                    {
                        company = SoeCompanyLookup.FindCompanyOfBuilding(em, building);
                        if (company == Entity.Null || em.HasComponent<Temp>(company)
                            || !SoeCompanyLookup.IsOperatingCompany(em, company, out prop) || prop != building)
                            continue;
                    }

                    // 1. 防止原版公司破产迁出导致一键解散全员
                    if (ironRiceBowl && em.HasComponent<MovingAway>(company))
                    {
                        em.RemoveComponent<MovingAway>(company);
                    }

                    if (!em.HasComponent<WorkProvider>(company) || !em.HasBuffer<Employee>(company))
                        continue;

                    if (!em.HasComponent<SoeEnterpriseEmployment>(building))
                    {
                        em.AddComponentData(building, SoeEnterpriseEmployment.CreateDefault());
                    }
                    if (!em.HasBuffer<SoeProtectedEmployee>(building))
                    {
                        em.AddBuffer<SoeProtectedEmployee>(building);
                    }

                    // 2. 清理已死亡/已删除/已退休或离开本地家庭的受保护员工
                    DynamicBuffer<SoeProtectedEmployee> roster = em.GetBuffer<SoeProtectedEmployee>(building);
                    for (int r = roster.Length - 1; r >= 0; r--)
                    {
                        Entity w = roster[r].m_Worker;
                        if (IsWorkerDeadOrGone(em, w) || !CanHoldJob(em, w))
                        {
                            roster.RemoveAtSwapBack(r);
                        }
                    }

                    // 3. 将公司现有存活在职员工同步进花名册
                    DynamicBuffer<Employee> employees = em.GetBuffer<Employee>(company);
                    for (int e = 0; e < employees.Length; e++)
                    {
                        Entity w = employees[e].m_Worker;
                        if (IsWorkerDeadOrGone(em, w) || !CanHoldJob(em, w)) continue;
                        if (!ContainsWorker(roster, w))
                        {
                            byte shift = em.HasComponent<Worker>(w) ? (byte)em.GetComponentData<Worker>(w).m_Shift : (byte)Workshift.Day;
                            byte lvl = employees[e].m_Level > 4 ? (byte)4 : employees[e].m_Level;
                            roster.Add(new SoeProtectedEmployee
                            {
                                m_Worker = w,
                                m_Level = lvl,
                                m_Shift = shift,
                            });
                        }
                    }

                    // 4. 先锁定目标员工编制（自定义编制且不低于在职受保护人数），便于按准确分学历槽位复岗与招工
                    SoeEnterpriseEmployment cfg = em.GetComponentData<SoeEnterpriseEmployment>(building);
                    WorkProvider wp = em.GetComponentData<WorkProvider>(company);
                    int floorCount = ironRiceBowl ? roster.Length : 0;
                    int effectiveMax = CompanyCashMath.ComputeEffectiveMaxWorkers(cfg.m_CustomMaxWorkers, wp.m_MaxWorkers, floorCount);
                    if (cfg.m_CustomMaxWorkers > 0 || wp.m_MaxWorkers < effectiveMax)
                    {
                        if (wp.m_MaxWorkers != effectiveMax)
                        {
                            wp.m_MaxWorkers = effectiveMax;
                            em.SetComponentData(company, wp);
                        }
                    }

                    // 5. 铁饭碗恢复：存活但被原版误裁员的员工立刻复岗（匹配有效学历槽位，避免与 WorkProviderSystem 反复裁招震荡）
                    if (ironRiceBowl)
                    {
                        employees = em.GetBuffer<Employee>(company);
                        Workplaces restoreSlots = ComputeFreeWorkplaces(em, building, company, effectiveMax, employees);

                        for (int r = roster.Length - 1; r >= 0; r--)
                        {
                            SoeProtectedEmployee entry = roster[r];
                            Entity w = entry.m_Worker;
                            if (IsWorkerDeadOrGone(em, w) || !CanHoldJob(em, w))
                            {
                                roster.RemoveAtSwapBack(r);
                                continue;
                            }

                            bool hasWorkerComp = em.HasComponent<Worker>(w);
                            Entity oldWorkplace = hasWorkerComp ? em.GetComponentData<Worker>(w).m_Workplace : Entity.Null;
                            bool attachedHere = hasWorkerComp && oldWorkplace == company;

                            if (!attachedHere)
                            {
                                // 避免在两家国企间互相抢人导致每帧乒乓
                                if (hasWorkerComp && oldWorkplace != Entity.Null && em.Exists(oldWorkplace)
                                    && em.HasComponent<SoeCompanyTag>(oldWorkplace))
                                {
                                    roster.RemoveAtSwapBack(r);
                                    continue;
                                }

                                // 若曾漂移至私企，先从旧单位 Employee 缓冲移除再复岗
                                if (hasWorkerComp && oldWorkplace != Entity.Null && em.Exists(oldWorkplace)
                                    && em.HasBuffer<Employee>(oldWorkplace))
                                {
                                    RemoveEmployeeFromBuffer(em.GetBuffer<Employee>(oldWorkplace), w);
                                }

                                byte restoreLevel = entry.m_Level > 4 ? (byte)4 : entry.m_Level;
                                if (!ContainsEmployee(employees, w))
                                {
                                    int picked = PickOpenWorkplaceLevel(ref restoreSlots, restoreLevel);
                                    if (picked < 0)
                                    {
                                        // 尚无对应学历空缺槽位：等待编制扩展生效后再复岗，避免刚复岗即被 WorkProviderSystem 裁撤
                                        continue;
                                    }
                                    restoreLevel = (byte)picked;
                                    restoreSlots[picked]--;
                                }

                                CancelPendingJobSeeker(em, w);

                                Worker restored = new Worker
                                {
                                    m_Workplace = company,
                                    m_Level = restoreLevel,
                                    m_LastCommuteTime = 0f,
                                    m_Shift = (Workshift)entry.m_Shift,
                                };
                                if (em.HasComponent<Worker>(w))
                                    em.SetComponentData(w, restored);
                                else
                                    em.AddComponentData(w, restored);

                                // 结构变更后重新获取 buffer 引用
                                employees = em.GetBuffer<Employee>(company);
                                roster = em.GetBuffer<SoeProtectedEmployee>(building);

                                if (restoreLevel != entry.m_Level && r < roster.Length && roster[r].m_Worker == w)
                                {
                                    entry.m_Level = restoreLevel;
                                    roster[r] = entry;
                                }
                            }

                            if (!ContainsEmployee(employees, w))
                            {
                                employees.Add(new Employee { m_Worker = w, m_Level = entry.m_Level });
                            }

                            if (em.HasComponent<Citizen>(w))
                            {
                                Citizen c = em.GetComponentData<Citizen>(w);
                                if (c.m_UnemploymentCounter != 0)
                                {
                                    c.m_UnemploymentCounter = 0;
                                    em.SetComponentData(w, c);
                                }
                            }
                        }
                    }

                    // 6. 主动吸纳失业人口补齐空缺编制（按原版分学历空缺槽位分配 m_Level，并取消在途求职任务）
                    if (hireUnemployed)
                    {
                        employees = em.GetBuffer<Employee>(company);
                        int openSlots = effectiveMax - employees.Length;
                        if (openSlots > 0)
                        {
                            Workplaces remainingSlots = ComputeFreeWorkplaces(em, building, company, effectiveMax, employees);
                            if (remainingSlots.TotalCount > 0)
                            {
                                if (!poolCreated)
                                {
                                    unemployedPool = m_UnemployedQuery.ToEntityArray(Allocator.Temp);
                                    poolCreated = true;
                                }

                                int hired = 0;
                                while (hired < MaxHiresPerCompanyPerPass && hired < openSlots && remainingSlots.TotalCount > 0
                                    && poolCursor < unemployedPool.Length && scanBudget > 0)
                                {
                                    scanBudget--;
                                    Entity candidate = unemployedPool[poolCursor++];
                                    if (!IsEligibleUnemployed(em, candidate, out byte eduLevel)) continue;

                                    int assignedLevel = PickOpenWorkplaceLevel(ref remainingSlots, eduLevel);
                                    if (assignedLevel < 0) break;

                                    CancelPendingJobSeeker(em, candidate);

                                    em.AddComponentData(candidate, new Worker
                                    {
                                        m_Workplace = company,
                                        m_Level = (byte)assignedLevel,
                                        m_LastCommuteTime = 0f,
                                        m_Shift = Workshift.Day,
                                    });

                                    Citizen cit = em.GetComponentData<Citizen>(candidate);
                                    cit.m_UnemploymentCounter = 0;
                                    em.SetComponentData(candidate, cit);

                                    // AddComponentData 后重新取 buffer
                                    employees = em.GetBuffer<Employee>(company);
                                    roster = em.GetBuffer<SoeProtectedEmployee>(building);

                                    if (!ContainsEmployee(employees, candidate))
                                    {
                                        employees.Add(new Employee { m_Worker = candidate, m_Level = (byte)assignedLevel });
                                    }
                                    if (!ContainsWorker(roster, candidate))
                                    {
                                        roster.Add(new SoeProtectedEmployee
                                        {
                                            m_Worker = candidate,
                                            m_Level = (byte)assignedLevel,
                                            m_Shift = (byte)Workshift.Day,
                                        });
                                    }
                                    remainingSlots[assignedLevel]--;
                                    hired++;
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                if (poolCreated && unemployedPool.IsCreated) unemployedPool.Dispose();
            }
        }

        internal static void SnapshotEmployeesToRoster(EntityManager em, Entity building, Entity company)
        {
            if (building == Entity.Null || company == Entity.Null) return;
            if (!em.Exists(building) || !em.Exists(company)) return;
            if (!em.HasBuffer<Employee>(company)) return;

            if (!em.HasBuffer<SoeProtectedEmployee>(building))
            {
                em.AddBuffer<SoeProtectedEmployee>(building);
            }

            DynamicBuffer<Employee> employees = em.GetBuffer<Employee>(company, true);
            DynamicBuffer<SoeProtectedEmployee> roster = em.GetBuffer<SoeProtectedEmployee>(building);
            for (int i = 0; i < employees.Length; i++)
            {
                Entity w = employees[i].m_Worker;
                if (IsWorkerDeadOrGone(em, w)) continue;
                if (!ContainsWorker(roster, w))
                {
                    byte shift = em.HasComponent<Worker>(w) ? (byte)em.GetComponentData<Worker>(w).m_Shift : (byte)Workshift.Day;
                    roster.Add(new SoeProtectedEmployee
                    {
                        m_Worker = w,
                        m_Level = employees[i].m_Level,
                        m_Shift = shift,
                    });
                }
            }
        }

        internal static bool IsWorkerDeadOrGone(EntityManager em, Entity worker)
        {
            if (worker == Entity.Null || !em.Exists(worker) || em.HasComponent<Deleted>(worker)) return true;
            if (!em.HasComponent<Citizen>(worker)) return true;
            return CitizenUtils.IsDead(em, worker);
        }

        private static bool CanHoldJob(EntityManager em, Entity citizen)
        {
            if (em.HasComponent<Game.Citizens.Student>(citizen)) return false;
            if (!em.HasComponent<HouseholdMember>(citizen)) return false;
            Entity hh = em.GetComponentData<HouseholdMember>(citizen).m_Household;
            if (hh == Entity.Null || !em.Exists(hh) || em.HasComponent<Deleted>(hh) || em.HasComponent<MovingAway>(hh))
                return false;
            Citizen c = em.GetComponentData<Citizen>(citizen);
            return CitizenUtils.IsWorkableCitizen(c, c.GetAge(), false, false);
        }

        private static Workplaces ComputeFreeWorkplaces(
            EntityManager em,
            Entity building,
            Entity company,
            int maxWorkers,
            DynamicBuffer<Employee> employees)
        {
            WorkplaceComplexity complexity = WorkplaceComplexity.Simple;
            if (em.HasComponent<PrefabRef>(company))
            {
                Entity companyPrefab = em.GetComponentData<PrefabRef>(company).m_Prefab;
                if (companyPrefab != Entity.Null && em.Exists(companyPrefab) && em.HasComponent<WorkplaceData>(companyPrefab))
                {
                    complexity = em.GetComponentData<WorkplaceData>(companyPrefab).m_Complexity;
                }
            }

            int buildingLevel = 1;
            if (em.HasComponent<PrefabRef>(building))
            {
                Entity bPrefab = em.GetComponentData<PrefabRef>(building).m_Prefab;
                if (bPrefab != Entity.Null && em.Exists(bPrefab) && em.HasComponent<SpawnableBuildingData>(bPrefab))
                {
                    int lvl = em.GetComponentData<SpawnableBuildingData>(bPrefab).m_Level;
                    if (lvl > 0) buildingLevel = lvl;
                }
            }

            Workplaces slots = EconomyUtils.CalculateNumberOfWorkplaces(maxWorkers, complexity, buildingLevel);
            for (int i = 0; i < employees.Length; i++)
            {
                int lvl = employees[i].m_Level;
                if (lvl >= 0 && lvl <= 4 && slots[lvl] > 0)
                {
                    slots[lvl]--;
                }
            }
            return slots;
        }

        private static int PickOpenWorkplaceLevel(ref Workplaces remaining, int preferredLevel)
        {
            int clamped = preferredLevel;
            if (clamped < 0) clamped = 0;
            if (clamped > 4) clamped = 4;

            for (int lvl = clamped; lvl >= 0; lvl--)
            {
                if (remaining[lvl] > 0) return lvl;
            }
            for (int lvl = clamped + 1; lvl <= 4; lvl++)
            {
                if (remaining[lvl] > 0) return lvl;
            }
            return -1;
        }

        private static void CancelPendingJobSeeker(EntityManager em, Entity citizen)
        {
            if (!em.HasComponent<HasJobSeeker>(citizen)) return;
            HasJobSeeker hjs = em.GetComponentData<HasJobSeeker>(citizen);
            if (hjs.m_Seeker != Entity.Null && em.Exists(hjs.m_Seeker) && !em.HasComponent<Deleted>(hjs.m_Seeker))
            {
                em.AddComponent<Deleted>(hjs.m_Seeker);
            }
            if (em.IsComponentEnabled<HasJobSeeker>(citizen))
            {
                em.SetComponentEnabled<HasJobSeeker>(citizen, false);
            }
        }

        private static void RemoveEmployeeFromBuffer(DynamicBuffer<Employee> buf, Entity worker)
        {
            for (int i = buf.Length - 1; i >= 0; i--)
            {
                if (buf[i].m_Worker == worker)
                {
                    buf.RemoveAtSwapBack(i);
                }
            }
        }

        internal static bool IsEligibleUnemployed(EntityManager em, Entity citizen, out byte level)
        {
            level = 0;
            if (IsWorkerDeadOrGone(em, citizen)) return false;
            if (em.HasComponent<Worker>(citizen) || em.HasComponent<Game.Citizens.Student>(citizen)) return false;
            if (!em.HasComponent<HouseholdMember>(citizen)) return false;

            Entity hh = em.GetComponentData<HouseholdMember>(citizen).m_Household;
            if (hh == Entity.Null || !em.Exists(hh) || em.HasComponent<Deleted>(hh)
                || em.HasComponent<MovingAway>(hh) || em.HasComponent<CommuterHousehold>(hh))
                return false;

            Citizen c = em.GetComponentData<Citizen>(citizen);
            if (!CitizenUtils.IsWorkableCitizen(c, c.GetAge(), false, false))
                return false;

            int edu = c.GetEducationLevel();
            if (edu < 0) edu = 0;
            if (edu > 4) edu = 4;
            level = (byte)edu;
            return true;
        }

        private static void ApplyEfficiencyPolicy(EntityManager em, Entity building, bool enabled)
        {
            if (!em.HasBuffer<Efficiency>(building)) return;
            DynamicBuffer<Efficiency> buf = em.GetBuffer<Efficiency>(building);
            int idx = -1;
            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i].m_Factor == EfficiencyFactor.GateBypass)
                {
                    idx = i;
                    break;
                }
            }

            if (enabled)
            {
                if (idx >= 0)
                {
                    if (Math.Abs(buf[idx].m_Efficiency - 1.15f) > 0.001f)
                    {
                        buf[idx] = new Efficiency(EfficiencyFactor.GateBypass, 1.15f);
                    }
                }
                else
                {
                    buf.Add(new Efficiency(EfficiencyFactor.GateBypass, 1.15f));
                }
            }
            else if (idx >= 0)
            {
                buf.RemoveAtSwapBack(idx);
            }
        }

        private static bool ContainsWorker(DynamicBuffer<SoeProtectedEmployee> roster, Entity worker)
        {
            for (int i = 0; i < roster.Length; i++)
            {
                if (roster[i].m_Worker == worker) return true;
            }
            return false;
        }

        private static bool ContainsEmployee(DynamicBuffer<Employee> employees, Entity worker)
        {
            for (int i = 0; i < employees.Length; i++)
            {
                if (employees[i].m_Worker == worker) return true;
            }
            return false;
        }
    }
}
