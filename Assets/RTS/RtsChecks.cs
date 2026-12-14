using System;
using System.Collections.Generic;

namespace RtsPrototype
{
    // Простые автоматические проверки без сторонних библиотек.
    // Кнопка в Unity запускает их на отдельных экземплярах мира.
    public static class RtsChecks
    {
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception(message); }
        private static void Step(RtsGame game, int seconds)
        { for (int i = 0; i < seconds; i++) game.Tick(); }
        private static Worker WorkerAt(RtsGame g, int index = 0) { return (Worker)g.units[index]; }

        public static string RunAll()
        {
            var tests = new Action[] { Start, GoldCycle, FiveTreeTrips, SharedSource, PartialStock,
                SwitchOrder, Death, DestroyBase, Detour, BuildAndResume, Unaffordable, Production, AttackByOrder, NoRetaliation };
            var errors = new List<string>();
            foreach (Action test in tests)
            {
                try { test(); }
                catch (Exception ex) { errors.Add(test.Method.Name + ": " + ex.Message); }
            }
            return "Проверок пройдено: " + (tests.Length - errors.Count) + "/" + tests.Length +
                (errors.Count == 0 ? "" : "\n" + string.Join("\n", errors.ToArray()));
        }

        private static void Start()
        {
            var g = new RtsGame();
            Check(g.units.Count == 2 && g.nodes.Count == 5 && g.home.isCompleted, "Начальные объекты");
            Check(g.storage.gold == 0 && g.storage.wood == 0, "Начальный счётчик");
            Check(g.nodes[0].remainingAmount == 2000 && g.nodes[1].remainingAmount == 250, "Запасы");
        }
        private static void GoldCycle()
        {
            var g = new RtsGame(); Worker w = WorkerAt(g); g.OrderGather(w, g.nodes[0]);
            Step(g, 2); Check(w.state == UnitState.Gathering && w.carriedAmount == 0, "Два шага к шахте");
            Step(g, 1); Check(w.carriedAmount == 50 && g.storage.gold == 0 && g.nodes[0].remainingAmount == 1950, "Добыча до доставки");
            Step(g, 2); Check(w.carriedAmount == 0 && g.storage.gold == 50 && w.lastResource == g.nodes[0], "Доставка и повтор");
        }
        private static void FiveTreeTrips()
        {
            var g = new RtsGame(); Worker w = WorkerAt(g, 1); ResourceNode tree = g.nodes[1]; g.OrderGather(w, tree);
            for (int i = 1; i <= 5; i++)
            {
                Step(g, 6);
                Check(g.storage.wood == i * 50 && tree.remainingAmount == 250 - i * 50, "Доставка " + i);
            }
            Check(g.IsWalkable(tree.position) && w.state == UnitState.Idle, "Дерево исчезло, рабочий ждёт");
            Step(g, 10); Check(g.storage.wood == 250, "Не переключается автоматически");
        }
        private static void SharedSource()
        {
            var g = new RtsGame(); ResourceNode tree = g.nodes[1]; tree.remainingAmount = 70;
            foreach (Unit u in g.units) { u.position = new Cell(1, 1); g.OrderGather((Worker)u, tree); }
            Step(g, 2);
            Check(WorkerAt(g).carriedAmount == 50 && WorkerAt(g, 1).carriedAmount == 20 && tree.remainingAmount == 0, "Общий остаток 70");
            Step(g, 2); Check(g.storage.wood == 70, "Обе доставки, без дублирования");
        }
        private static void PartialStock()
        {
            var n = new ResourceNode(ResourceType.Gold, new Cell(0, 0), 30, 1);
            Check(n.Gather(50) == 30 && n.Gather(50) == 0, "Последняя неполная порция");
        }
        private static void SwitchOrder()
        {
            var g = new RtsGame(); Worker w = WorkerAt(g); g.OrderGather(w, g.nodes[0]); Step(g, 3);
            g.OrderGather(w, g.nodes[1]);
            Check(w.carriedAmount == 50 && w.lastResource == g.nodes[1], "Запомнен новый источник, старый груз сохранён");
            Step(g, 2); Check(g.storage.gold == 50 && w.carriedAmount == 0, "Сначала доставлено золото");
            Step(g, 20); Check(g.storage.wood > 0, "Затем началась добыча дерева");
        }
        private static void Death()
        {
            var g = new RtsGame(); Worker w = WorkerAt(g); g.OrderGather(w, g.nodes[0]); Step(g, 3);
            g.Damage(w, 1000); Step(g, 10);
            Check(w.state == UnitState.Dead && w.carriedAmount == 0 && g.storage.gold == 0 && g.nodes[0].remainingAmount == 1950, "Груз погибшего потерян");
        }
        private static void DestroyBase()
        {
            var g = new RtsGame(); Worker w = WorkerAt(g); g.OrderGather(w, g.nodes[0]); Step(g, 3);
            g.Damage(g.home, 10000); Step(g, 10);
            Check(w.state == UnitState.Idle && w.carriedAmount == 50 && g.storage.gold == 0 && g.nodes[0].remainingAmount == 1950, "Добыча остановлена, груз сохранён");
            Check(g.IsWalkable(g.home.position), "Клетка разрушенной базы свободна");
        }
        private static void Detour()
        {
            var g = new RtsGame(); Worker w = WorkerAt(g);
            g.buildings.Add(new Building(BuildingType.Enemy, new Cell(3, 4)));
            Cell? step = g.FindNextStep(w.position, g.nodes[0].position, true);
            Check(step.HasValue && !step.Value.Equals(new Cell(3, 4)) && step.Value.Distance(w.position) == 1, "Препятствие обойдено");
            g.OrderGather(w, g.nodes[0]); Step(g, 20); Check(g.storage.gold > 0, "Путь в обход действительно ведёт к доставке");
        }
        private static void BuildAndResume()
        {
            var g = new RtsGame(); Worker w = WorkerAt(g); g.storage.gold = 100; g.storage.wood = 75;
            g.OrderGather(w, g.nodes[0]); Step(g, 3);
            Check(g.OrderBuild(w, new Cell(3, 3)), "Приказ строить");
            Building b = g.BuildingAt(new Cell(3, 3));
            Check(w.carriedAmount == 50 && !b.isCompleted && g.storage.gold == 0 && g.storage.wood == 0, "Оплата, сохранение груза");
            Step(g, 2); Check(g.storage.gold == 50 && w.carriedAmount == 0, "Сначала доставка");
            Step(g, 15); Check(b.isCompleted && w.lastResource == g.nodes[0] && w.targetBuilding == null, "Достроил и вернулся к старому источнику");
        }
        private static void Unaffordable()
        {
            var g = new RtsGame(); Check(!g.OrderBuild(WorkerAt(g), new Cell(3, 3)), "Запрещено без ресурсов");
            Check(g.buildings.Count == 1 && g.storage.gold == 0 && g.storage.wood == 0, "Состояние не изменилось");
        }
        private static void Production()
        {
            var g = new RtsGame(); g.storage.gold = 25; g.storage.wood = 10;
            Check(g.QueueUnit(g.home), "Заказ рабочего"); Step(g, 2); Check(g.units.Count == 2, "Ещё не готов");
            Step(g, 1); Check(g.units.Count == 3 && g.units[2] is Worker && g.storage.gold == 0 && g.storage.wood == 0, "Готов на третьей секунде");
            var b = new Building(BuildingType.Barracks, new Cell(3, 3)); g.buildings.Add(b);
            Check(!g.QueueUnit(b), "Нельзя производить в незавершённой казарме");
            b.UpdateConstruction(); for (int i = 0; i < 7; i++) b.UpdateConstruction();
            g.storage.gold = 50; g.storage.wood = 20; Check(g.QueueUnit(b), "Заказ солдата");
            Step(g, 5); Check(g.units.Count == 4 && !(g.units[3] is Worker), "Готовый солдат");
        }
        private static void AttackByOrder()
        {
            var g = new RtsGame(); var soldier = new Unit(100, new Cell(3, 3)); g.units.Add(soldier);
            var enemy = new Building(BuildingType.Enemy, new Cell(4, 3)); g.buildings.Add(enemy);
            Step(g, 1); Check(enemy.health == 250, "Нет приказа — нет атаки");
            g.OrderAttack(soldier, enemy); Step(g, 1); Check(enemy.health == 230, "60 - 40 = 20");
            Step(g, 12); Check(enemy.health == 0 && g.IsWalkable(enemy.position) && soldier.state == UnitState.Idle, "Цель уничтожена");
        }
        private static void NoRetaliation()
        {
            var g = new RtsGame(); Worker w = WorkerAt(g); g.OrderGather(w, g.nodes[0]);
            g.Damage(w, 10); Check(w.health == 90 && w.state == UnitState.MovingToResource, "Не бросает работу от удара");
            Step(g, 5); Check(g.storage.gold == 50, "Продолжает добывать");
        }
    }
}
