using System;
using System.Collections.Generic;

namespace RtsPrototype
{
    // Координаты клетки. X и Y принимают значения от 0 до 5.
    public struct Cell : IEquatable<Cell>
    {
        public readonly int x, y;
        public Cell(int x, int y) { this.x = x; this.y = y; }
        public bool Equals(Cell other) { return x == other.x && y == other.y; }
        public override bool Equals(object obj) { return obj is Cell && Equals((Cell)obj); }
        public override int GetHashCode() { return x * 31 + y; }
        public override string ToString() { return "(" + x + ", " + y + ")"; }
        public int Distance(Cell other) { return Math.Abs(x - other.x) + Math.Abs(y - other.y); }
    }

    public enum ResourceType { Gold, Wood }
    public enum BuildingType { Headquarters, Barracks, Enemy }
    public enum UnitState
    {
        Idle, MovingToResource, Gathering, ReturningToBase,
        MovingToBuilding, Building, Attacking, Moving, Dead
    }

    // Общие характеристики зданий и юнитов.
    public abstract class Entity
    {
        public string name;
        public Cell position;
        public int health, maxHealth, armor;
        public bool enemy;
        public bool IsAlive { get { return health > 0; } }

        // Броня уменьшает каждый удар, а здоровье не опускается ниже нуля.
        public void TakeDamage(int damage)
        {
            if (!IsAlive || damage <= 0) return;
            int actualDamage = Math.Max(0, damage - armor);
            health = Math.Max(0, health - actualDamage);
        }
    }

    public class Resources
    {
        public int gold, wood;
        public bool TrySpend(int goldCost, int woodCost)
        {
            if (goldCost < 0 || woodCost < 0 || gold < goldCost || wood < woodCost) return false;
            gold -= goldCost;
            wood -= woodCost;
            return true;
        }
    }

    // Рудник и дерево отличаются запасом, типом ресурса и временем добычи.
    public class ResourceNode
    {
        public readonly ResourceType resourceType;
        public readonly Cell position;
        public int remainingAmount;
        public readonly int gatherTime;
        public bool IsAvailable { get { return remainingAmount > 0; } }

        public ResourceNode(ResourceType type, Cell position, int amount, int time)
        {
            resourceType = type; this.position = position;
            remainingAmount = Math.Max(0, amount); gatherTime = Math.Max(1, time);
        }

        // Если два рабочих добывают одновременно, каждый берёт только остаток.
        public int Gather(int amount)
        {
            int gathered = Math.Min(Math.Max(0, amount), remainingAmount);
            remainingAmount -= gathered;
            return gathered;
        }
    }

    public class ProductionOrder
    {
        public readonly bool worker;
        public int remainingTime;
        public ProductionOrder(bool worker, int time)
        { this.worker = worker; remainingTime = time; }
    }

    public class Building : Entity
    {
        public BuildingType type;
        public int goldCost, woodCost, constructionTime, remainingTime;
        public bool isCompleted;
        public readonly Queue<ProductionOrder> production = new Queue<ProductionOrder>();

        public Building(BuildingType type, Cell position)
        {
            this.type = type; this.position = position;
            name = type == BuildingType.Headquarters ? "Главное здание" :
                   type == BuildingType.Barracks ? "Казарма" : "Вражеское здание";
            enemy = type == BuildingType.Enemy;
            health = maxHealth = type == BuildingType.Headquarters ? 500 : 250;
            armor = 40;
            goldCost = type == BuildingType.Barracks ? 100 : 0;
            woodCost = type == BuildingType.Barracks ? 75 : 0;
            constructionTime = type == BuildingType.Barracks ? 8 : 0;
            remainingTime = constructionTime;
            isCompleted = remainingTime == 0;
        }

        // Вызывается только тогда, когда рабочий находится рядом со зданием.
        public void UpdateConstruction()
        {
            if (!IsAlive || isCompleted) return;
            remainingTime = Math.Max(0, remainingTime - 1);
            if (remainingTime == 0) isCompleted = true;
        }
    }

    public class Unit : Entity
    {
        public int id;
        public int damage = 60;
        public readonly float moveSpeed = 1.0f; // Одна клетка за секунду.
        public UnitState state = UnitState.Idle;
        public Entity attackTarget;
        public Cell moveTarget;

        public Unit(int id, Cell position)
        {
            this.id = id; this.position = position;
            name = "Солдат"; health = maxHealth = 100; armor = 10;
        }

        // Урон рассчитывает сама цель. Атакуем лишь соседнюю вражескую клетку.
        public void Attack(Entity target)
        {
            if (IsAlive && target != null && target.IsAlive && enemy != target.enemy &&
                position.Distance(target.position) == 1)
                target.TakeDamage(damage);
        }
    }

    // Все рабочие одинаковые; работа определяется приказом, а не профессией.
    public class Worker : Unit
    {
        public readonly int carryCapacity = 50;
        public int carriedAmount;
        public ResourceType? carriedResourceType;
        public ResourceNode lastResource; // Запомненный источник игрока.
        public Building targetBuilding;  // Временная задача: построить здание.
        public int gatherElapsed;

        public Worker(int id, Cell position) : base(id, position)
        { name = "Рабочий"; armor = 0; damage = 10; }

        public void GatherResource(ResourceNode target)
        {
            if (!IsAlive || carriedAmount != 0 || !target.IsAvailable) return;
            carriedAmount = target.Gather(carryCapacity);
            carriedResourceType = carriedAmount > 0 ? (ResourceType?)target.resourceType : null;
        }

        public void DeliverResources(Resources storage)
        {
            if (!IsAlive) return;
            if (carriedResourceType == ResourceType.Gold) storage.gold += carriedAmount;
            else if (carriedResourceType == ResourceType.Wood) storage.wood += carriedAmount;
            carriedAmount = 0;
            carriedResourceType = null;
        }
    }

    // Игровой мир. Unity не нужна для выполнения этой логики и тестов.
    public class RtsGame
    {
        public const int Size = 6;
        public readonly Resources storage = new Resources();
        public readonly List<ResourceNode> nodes = new List<ResourceNode>();
        public readonly List<Building> buildings = new List<Building>();
        public readonly List<Unit> units = new List<Unit>();
        public readonly Building home;
        public int seconds { get; private set; }
        public string message = "Выберите рабочего, затем ресурс.";
        private int nextId = 1;

        public RtsGame()
        {
            home = new Building(BuildingType.Headquarters, new Cell(1, 4));
            buildings.Add(home);
            nodes.Add(new ResourceNode(ResourceType.Gold, new Cell(5, 4), 2000, 1));
            nodes.Add(new ResourceNode(ResourceType.Wood, new Cell(1, 0), 250, 2));
            nodes.Add(new ResourceNode(ResourceType.Wood, new Cell(2, 0), 250, 2));
            nodes.Add(new ResourceNode(ResourceType.Wood, new Cell(4, 0), 250, 2));
            nodes.Add(new ResourceNode(ResourceType.Wood, new Cell(5, 1), 250, 2));
            // Соседние клетки базы. Рабочие ждут первого приказа.
            units.Add(new Worker(nextId++, new Cell(2, 4)));
            units.Add(new Worker(nextId++, new Cell(1, 3)));
        }

        public bool InBounds(Cell p) { return p.x >= 0 && p.y >= 0 && p.x < Size && p.y < Size; }
        public ResourceNode ResourceAt(Cell p)
        { return nodes.Find(n => n.IsAvailable && n.position.Equals(p)); }
        public Building BuildingAt(Cell p)
        { return buildings.Find(b => b.IsAlive && b.position.Equals(p)); }
        public List<Unit> UnitsAt(Cell p)
        { return units.FindAll(u => u.IsAlive && u.position.Equals(p)); }

        // Живое здание или неисчерпанный ресурс блокируют клетку.
        // Юниты пока могут делить клетку; это упрощает совместную добычу.
        public bool IsWalkable(Cell p)
        { return InBounds(p) && ResourceAt(p) == null && BuildingAt(p) == null; }
        public bool CanPlace(Cell p)
        { return IsWalkable(p) && UnitsAt(p).Count == 0; }

        private IEnumerable<Cell> Neighbors(Cell p)
        {
            Cell[] options = { new Cell(p.x + 1, p.y), new Cell(p.x - 1, p.y),
                               new Cell(p.x, p.y + 1), new Cell(p.x, p.y - 1) };
            foreach (Cell c in options) if (InBounds(c)) yield return c;
        }

        private bool AtGoal(Cell p, Cell goal, bool adjacent)
        { return adjacent ? p.Distance(goal) == 1 : p.Equals(goal); }

        // BFS (поиск в ширину): ищем кратчайший путь по свободным клеткам.
        // Если цель — ресурс или здание, ищем любую соседнюю клетку.
        public Cell? FindNextStep(Cell start, Cell goal, bool adjacent)
        {
            if (!InBounds(start) || !InBounds(goal)) return null;
            if (AtGoal(start, goal, adjacent)) return start;
            Queue<Cell> queue = new Queue<Cell>();
            Dictionary<Cell, Cell> parent = new Dictionary<Cell, Cell>();
            queue.Enqueue(start); parent[start] = start;
            while (queue.Count > 0)
            {
                Cell current = queue.Dequeue();
                foreach (Cell next in Neighbors(current))
                {
                    if (!IsWalkable(next) || parent.ContainsKey(next)) continue;
                    parent[next] = current;
                    if (AtGoal(next, goal, adjacent))
                    {
                        // Возвращаем лишь первый шаг. На следующей секунде путь ищется снова.
                        Cell step = next;
                        while (!parent[step].Equals(start)) step = parent[step];
                        return step;
                    }
                    queue.Enqueue(next);
                }
            }
            return null; // Пути нет: стоим и попробуем снова в следующую секунду.
        }

        private bool MoveOneCell(Unit u, Cell goal, bool adjacent)
        {
            Cell? step = FindNextStep(u.position, goal, adjacent);
            if (step.HasValue) u.position = step.Value;
            return AtGoal(u.position, goal, adjacent);
        }

        private void Idle(Unit u)
        {
            u.state = UnitState.Idle;
            u.attackTarget = null;
            Worker w = u as Worker;
            if (w != null) { w.targetBuilding = null; w.gatherElapsed = 0; }
        }

        // Приказ игрока: запомнить конкретный источник и приступить к работе.
        public void OrderGather(Worker w, ResourceNode source)
        {
            if (w == null || !w.IsAlive || source == null || !source.IsAvailable || !home.IsAlive) return;
            w.lastResource = source;
            w.targetBuilding = null;
            w.attackTarget = null;
            w.gatherElapsed = 0;
            if (w.carriedAmount > 0) GoHome(w);
            else ResumeGathering(w);
        }

        public void ResumeGathering(Worker w)
        {
            w.targetBuilding = null;
            w.gatherElapsed = 0;
            if (!home.IsAlive || w.lastResource == null || !w.lastResource.IsAvailable)
            { Idle(w); return; }
            w.state = w.position.Distance(w.lastResource.position) == 1 ?
                UnitState.Gathering : UnitState.MovingToResource;
        }

        // Приказ строить: сначала проверяем место и ресурсы, затем резервируем клетку.
        public bool OrderBuild(Worker w, Cell p)
        {
            if (w == null || !w.IsAlive || !home.IsAlive || !CanPlace(p))
            { message = "Нельзя строить здесь (или база уничтожена)."; return false; }
            if (!FindNextStep(w.position, p, true).HasValue)
            { message = "Нет пути к месту строительства."; return false; }
            Building b = new Building(BuildingType.Barracks, p);
            if (!storage.TrySpend(b.goldCost, b.woodCost))
            { message = "Не хватает ресурсов: нужно 100 золота и 75 дерева."; return false; }
            buildings.Add(b);
            OrderAssist(w, b);
            message = "Казарма заложена. Рабочий начинает выполнять приказ.";
            return true;
        }

        // Можно назначить другого рабочего на уже начатую стройку.
        public void OrderAssist(Worker w, Building b)
        {
            if (w == null || !w.IsAlive || b == null || !b.IsAlive || b.enemy || b.isCompleted) return;
            if (!home.IsAlive && w.carriedAmount > 0) { Idle(w); return; }
            w.targetBuilding = b;
            w.attackTarget = null;
            w.gatherElapsed = 0;
            if (w.carriedAmount > 0) GoHome(w);
            else GoBuild(w);
        }

        private void GoBuild(Worker w)
        {
            if (w.targetBuilding == null || !w.targetBuilding.IsAlive || w.targetBuilding.isCompleted)
            { ResumeGathering(w); return; }
            w.state = w.position.Distance(w.targetBuilding.position) == 1 ?
                UnitState.Building : UnitState.MovingToBuilding;
        }

        private void GoHome(Worker w)
        {
            if (!home.IsAlive) { Idle(w); return; }
            w.state = UnitState.ReturningToBase;
            // Если уже стоим рядом с базой, доставляем сразу.
            if (w.position.Distance(home.position) == 1) FinishDelivery(w);
        }

        private void FinishDelivery(Worker w)
        {
            if (!home.IsAlive || w.position.Distance(home.position) != 1) return;
            w.DeliverResources(storage);
            if (w.targetBuilding != null) GoBuild(w);
            else ResumeGathering(w);
        }

        public void OrderMove(Unit u, Cell p)
        {
            if (u == null || !u.IsAlive || !IsWalkable(p)) return;
            Idle(u); u.moveTarget = p; u.state = UnitState.Moving;
        }

        // Только прямой приказ разрешает атаку. При получении урона автоответа нет.
        public void OrderAttack(Unit u, Entity target)
        {
            if (u == null || !u.IsAlive || target == null || !target.IsAlive || u.enemy == target.enemy) return;
            Idle(u); u.attackTarget = target; u.state = UnitState.Attacking;
        }

        // Оплата производства сразу, новый юнит появляется после истечения таймера.
        public bool QueueUnit(Building b)
        {
            if (b == null || !b.IsAlive || !b.isCompleted || b.enemy) return false;
            bool worker = b.type == BuildingType.Headquarters;
            if (!storage.TrySpend(worker ? 25 : 50, worker ? 10 : 20))
            { message = "Не хватает ресурсов для производства."; return false; }
            b.production.Enqueue(new ProductionOrder(worker, worker ? 3 : 5));
            message = "Юнит добавлен в очередь производства.";
            return true;
        }

        private void UpdateProduction(Building b)
        {
            if (!b.IsAlive || !b.isCompleted || b.production.Count == 0) return;
            ProductionOrder order = b.production.Peek();
            order.remainingTime = Math.Max(0, order.remainingTime - 1);
            if (order.remainingTime > 0) return;
            foreach (Cell p in Neighbors(b.position))
            {
                if (!IsWalkable(p)) continue;
                Unit u = order.worker ? (Unit)new Worker(nextId++, p) : new Unit(nextId++, p);
                units.Add(u); b.production.Dequeue(); return;
            }
            // Если все выходы заблокированы, готовый юнит ждёт свободную клетку.
        }

        // Отладочный удар тоже обрабатывает смерть, но не меняет приказ живого юнита.
        public void Damage(Entity target, int damage)
        {
            if (target == null) return;
            target.TakeDamage(damage);
            HandleDeaths();
        }

        private void HandleDeaths()
        {
            foreach (Unit u in units)
            {
                if (u.IsAlive) continue;
                Idle(u); u.state = UnitState.Dead;
                Worker w = u as Worker;
                if (w != null) { w.carriedAmount = 0; w.carriedResourceType = null; }
            }
            foreach (Building b in buildings) if (!b.IsAlive) b.production.Clear();
            if (!home.IsAlive)
            {
                foreach (Unit u in units)
                {
                    Worker w = u as Worker;
                    if (w != null && w.IsAlive && (w.state == UnitState.Gathering ||
                        w.state == UnitState.MovingToResource || w.state == UnitState.ReturningToBase))
                        Idle(w); // Добыча остановлена. Груз сохраняется, пока рабочий жив.
                }
            }
        }

        // Один вызов Tick = одна игровая секунда. Никаких мгновенных телепортов.
        public void Tick()
        {
            seconds++;
            HandleDeaths();
            HashSet<Building> worked = new HashSet<Building>();
            foreach (Unit u in units)
            {
                if (!u.IsAlive) continue;
                Worker w = u as Worker;
                switch (u.state)
                {
                    case UnitState.MovingToResource:
                        if (w.lastResource == null || !w.lastResource.IsAvailable || !home.IsAlive) Idle(w);
                        else if (MoveOneCell(w, w.lastResource.position, true))
                        { w.state = UnitState.Gathering; w.gatherElapsed = 0; }
                        break;
                    case UnitState.Gathering:
                        if (!home.IsAlive || w.lastResource == null || !w.lastResource.IsAvailable)
                        { Idle(w); break; }
                        if (w.position.Distance(w.lastResource.position) != 1)
                        { w.state = UnitState.MovingToResource; w.gatherElapsed = 0; break; }
                        // Копим время добычи; только по завершении выдаём ресурс.
                        w.gatherElapsed++;
                        if (w.gatherElapsed >= w.lastResource.gatherTime)
                        {
                            w.GatherResource(w.lastResource); w.gatherElapsed = 0;
                            if (w.carriedAmount > 0) GoHome(w);
                            else Idle(w);
                        }
                        break;
                    case UnitState.ReturningToBase:
                        if (!home.IsAlive) Idle(w);
                        else if (MoveOneCell(w, home.position, true)) FinishDelivery(w);
                        break;
                    case UnitState.MovingToBuilding:
                        if (w.targetBuilding == null || !w.targetBuilding.IsAlive || w.targetBuilding.isCompleted)
                            ResumeGathering(w);
                        else if (MoveOneCell(w, w.targetBuilding.position, true)) w.state = UnitState.Building;
                        break;
                    case UnitState.Building:
                        Building b = w.targetBuilding;
                        if (b == null || !b.IsAlive || b.isCompleted) { ResumeGathering(w); break; }
                        if (w.position.Distance(b.position) != 1) { GoBuild(w); break; }
                        // Одна секунда прогресса на здание, даже если строителей несколько.
                        if (worked.Add(b)) b.UpdateConstruction();
                        if (b.isCompleted) ResumeGathering(w);
                        break;
                    case UnitState.Attacking:
                        if (u.attackTarget == null || !u.attackTarget.IsAlive) { Idle(u); break; }
                        if (u.position.Distance(u.attackTarget.position) == 1)
                        {
                            u.Attack(u.attackTarget); HandleDeaths();
                            if (!u.attackTarget.IsAlive) Idle(u);
                        }
                        else MoveOneCell(u, u.attackTarget.position, true);
                        break;
                    case UnitState.Moving:
                        if (MoveOneCell(u, u.moveTarget, false)) Idle(u);
                        break;
                }
            }
            // Второй рабочий может исчерпать общий источник или закончить общую стройку.
            foreach (Unit u in units)
            {
                Worker w = u as Worker;
                if (w == null || !w.IsAlive) continue;
                if ((w.state == UnitState.Gathering || w.state == UnitState.MovingToResource) &&
                    (w.lastResource == null || !w.lastResource.IsAvailable)) Idle(w);
                if (w.state == UnitState.Building && w.targetBuilding != null && w.targetBuilding.isCompleted)
                    ResumeGathering(w);
            }
            foreach (Building b in buildings) UpdateProduction(b);
        }

        // Только для проверки боевой механики в прототипе; в начале врагов нет.
        public bool AddTestEnemy()
        {
            for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
            {
                Cell p = new Cell(x, y);
                if (!CanPlace(p)) continue;
                buildings.Add(new Building(BuildingType.Enemy, p)); return true;
            }
            return false;
        }
    }
}
