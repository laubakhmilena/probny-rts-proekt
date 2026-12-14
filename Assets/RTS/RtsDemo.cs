using UnityEngine;
using RtsPrototype;
using System.Collections.Generic;

// Визуальная оболочка. Все игровые правила находятся в RtsLogic.cs.
// Для запуска не нужны модели, спрайты, префабы или объекты на сцене.
public class RtsDemo : MonoBehaviour
{
    private RtsGame game;
    private Unit selected;
    private Building selectedBuilding;
    private bool buildMode;
    private bool running = true;
    private float elapsed;
    private string testResult = "";
    private Vector2 scroll;

    // Unity сама создаёт объект при запуске любой сцены.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindObjectOfType<RtsDemo>() == null)
            new GameObject("RTS Prototype").AddComponent<RtsDemo>();
    }

    private void Awake() { ResetGame(); }

    private void ResetGame()
    {
        game = new RtsGame(); selected = null; selectedBuilding = null;
        buildMode = false; elapsed = 0f; running = true; testResult = "";
    }

    private void Update()
    {
        if (game == null || !running) return;
        // Накопление реального времени. Один Tick — одна секунда симуляции.
        elapsed += Time.deltaTime;
        while (elapsed >= 1.0f)
        {
            elapsed -= 1.0f;
            game.Tick();
        }
    }

    // Обработка щелчка по клетке карты.
    private void ClickCell(Cell cell)
    {
        if (selected != null && !selected.IsAlive) selected = null;
        if (buildMode)
        {
            if (game.OrderBuild(selected as Worker, cell)) buildMode = false;
            return;
        }
        ResourceNode source = game.ResourceAt(cell);
        Building b = game.BuildingAt(cell);
        if (source != null)
        {
            Worker worker = selected as Worker;
            if (worker != null)
            {
                game.OrderGather(worker, source);
                game.message = game.home.IsAlive ? "Приказ на добычу принят." : "База уничтожена: добыча невозможна.";
            }
            return;
        }
        if (b != null)
        {
            if (b.enemy && selected != null) { game.OrderAttack(selected, b); return; }
            if (!b.enemy && !b.isCompleted && selected is Worker)
            { game.OrderAssist((Worker)selected, b); return; }
            selectedBuilding = b; selected = null; return;
        }
        List<Unit> here = game.UnitsAt(cell);
        if (here.Count > 0)
        {
            // Если несколько рабочих стоят в одной клетке, повторный клик выбирает следующего.
            int index = here.IndexOf(selected);
            selected = here[(index + 1) % here.Count]; selectedBuilding = null;
            game.message = "Выбран " + selected.name + " #" + selected.id;
            return;
        }
        if (selected != null) game.OrderMove(selected, cell);
        else selectedBuilding = null;
    }

    private string StateName(UnitState state)
    {
        switch (state)
        {
            case UnitState.Idle: return "Ждёт указаний";
            case UnitState.MovingToResource: return "Идёт к ресурсу";
            case UnitState.Gathering: return "Добывает";
            case UnitState.ReturningToBase: return "Несёт на базу";
            case UnitState.MovingToBuilding: return "Идёт строить";
            case UnitState.Building: return "Строит";
            case UnitState.Attacking: return "Атакует";
            case UnitState.Moving: return "Идёт";
            default: return "Погиб";
        }
    }

    private string CellLabel(Cell p)
    {
        ResourceNode source = game.ResourceAt(p);
        if (source != null) return (source.resourceType == ResourceType.Gold ? "Рудник" : "Ель") + "\n" + source.remainingAmount;
        Building b = game.BuildingAt(p);
        if (b != null) return (b.type == BuildingType.Headquarters ? "База" : b.enemy ? "Враг" : "Казарма") +
            "\n" + (b.isCompleted ? b.health + " HP" : "стройка " + b.remainingTime + "с");
        List<Unit> here = game.UnitsAt(p);
        if (here.Count == 0) return "·";
        string label = "";
        foreach (Unit u in here) label += (u == selected ? ">" : "") + (u is Worker ? "Р" : "С") + u.id + " ";
        return label.TrimEnd();
    }

    private Color CellColor(Cell p)
    {
        ResourceNode source = game.ResourceAt(p);
        if (source != null) return source.resourceType == ResourceType.Gold ? new Color(0.94f, 0.75f, 0.31f) : new Color(0.38f, 0.8f, 0.43f);
        Building b = game.BuildingAt(p);
        if (b != null) return b.enemy ? new Color(0.95f, 0.45f, 0.42f) : new Color(0.49f, 0.74f, 0.98f);
        if (selected != null && selected.IsAlive && selected.position.Equals(p)) return Color.yellow;
        if (game.UnitsAt(p).Count > 0) return new Color(0.72f, 0.88f, 1f);
        return new Color(0.76f, 0.78f, 0.76f);
    }

    private void OnGUI()
    {
        if (game == null) return;
        if (selected != null && !selected.IsAlive) { selected = null; buildMode = false; }
        if (selectedBuilding != null && !selectedBuilding.IsAlive) selectedBuilding = null;
        // Простой служебный интерфейс, а не игровой дизайн.
        float width = Mathf.Max(300, Screen.width - 16);
        GUILayout.BeginArea(new Rect(8, 8, width, Mathf.Max(100, Screen.height - 16)), GUI.skin.box);
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.Label("RTS Base Builder | " + game.seconds + " сек. | Золото: " + game.storage.gold + " | Дерево: " + game.storage.wood);
        GUILayout.Label("Клик по рабочему → клик по дереву или руднику. Повторный клик по общей клетке меняет выбранного юнита.");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(running ? "Пауза" : "Продолжить")) running = !running;
        if (GUILayout.Button("+1 секунда")) { running = false; game.Tick(); }
        if (GUILayout.Button("Новая игра")) ResetGame();
        GUILayout.EndHorizontal();
        float cellSize = Mathf.Clamp((width - 48) / RtsGame.Size - 4, 42, 78);
        for (int y = 0; y < RtsGame.Size; y++)
        {
            GUILayout.BeginHorizontal();
            for (int x = 0; x < RtsGame.Size; x++)
            {
                Cell p = new Cell(x, y);
                Color previous = GUI.backgroundColor;
                GUI.backgroundColor = CellColor(p);
                if (GUILayout.Button(CellLabel(p), GUILayout.Width(cellSize), GUILayout.Height(cellSize))) ClickCell(p);
                GUI.backgroundColor = previous;
            }
            GUILayout.EndHorizontal();
        }
        if (selected != null)
        {
            GUILayout.Label(selected.name + " #" + selected.id + " | HP " + selected.health + "/" + selected.maxHealth + " | " + StateName(selected.state) + " | " + selected.position);
            Worker w = selected as Worker;
            if (w != null)
            {
                GUILayout.Label("Груз: " + w.carriedAmount + "/50 " + (w.carriedResourceType.HasValue ? w.carriedResourceType.Value.ToString() : "") +
                    " | Источник: " + (w.lastResource == null ? "нет" : w.lastResource.position.ToString()) + " | Добыча: " + w.gatherElapsed + " сек.");
                if (GUILayout.Button(buildMode ? "Отменить выбор места" : "Построить казарму (100 золота, 75 дерева)")) buildMode = !buildMode;
                if (buildMode) GUILayout.Label("Выбери свободную клетку. Стоимость списывается из запасов базы.");
            }
        }
        if (selectedBuilding != null)
        {
            Building b = selectedBuilding;
            GUILayout.Label(b.name + " | HP " + b.health + "/" + b.maxHealth + " | В очереди: " + b.production.Count);
            if (!b.enemy && b.isCompleted && GUILayout.Button(b.type == BuildingType.Headquarters ? "Рабочий (25 зол., 10 дер., 3 сек.)" : "Солдат (50 зол., 20 дер., 5 сек.)")) game.QueueUnit(b);
            if (b.production.Count > 0) GUILayout.Label("До готовности: " + b.production.Peek().remainingTime + " сек.");
        }
        GUILayout.Label(game.message);
        GUILayout.Label("Рабочие и солдаты:");
        foreach (Unit u in game.units)
        {
            if (!u.IsAlive) continue;
            Worker w = u as Worker;
            string summary = u.name + " #" + u.id + ": " + StateName(u.state) + " | " + u.position + " | HP " + u.health;
            if (w != null) summary += " | груз " + w.carriedAmount;
            // Альтернативный выбор юнита, если несколько стоят в одной клетке.
            if (GUILayout.Button(summary)) { selected = u; selectedBuilding = null; buildMode = false; }
        }
        GUILayout.Space(8);
        GUILayout.Label("Отладочные команды (не часть обычной игры):");
        if (GUILayout.Button("Добавить вражеское здание")) game.AddTestEnemy();
        if (GUILayout.Button("Нанести 10 урона выбранному юниту")) game.Damage(selected, 10);
        if (GUILayout.Button("Нанести 100 урона выбранному юниту")) game.Damage(selected, 100);
        if (GUILayout.Button("Уничтожить главное здание")) game.Damage(game.home, 10000);
        if (GUILayout.Button("Запустить автоматические проверки")) testResult = RtsChecks.RunAll();
        if (testResult != "") GUILayout.Label(testResult);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}
