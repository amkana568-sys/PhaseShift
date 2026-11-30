using Godot;
using System;
using System.Collections.Generic;

public partial class Main : Node2D
{
	private const float Speed = 310f;
	private const float Gravity = 1200f;
	private const float JumpForce = -480f;
	private const float PlayerFallLimit = 1050f;
	private const string SavePath = "user://phaseshift_save.cfg";
	private const string BackgroundPath = "res://Assets/phase_background.png";

	private CharacterBody2D _player = null!;
	private Camera2D _gameCamera = null!;
	private TextureRect _gameBackground = null!;
	private Label _statusLabel = null!;
	private Label _gameOverLabel = null!;
	private Label _menuBestScoreLabel = null!;

	private Control _mainMenuPanel = null!;
	private Control _controlsPanel = null!;
	private Control _hudPanel = null!;
	private Control _gameOverPanel = null!;
	private CanvasLayer _backgroundLayer = null!;

	private readonly List<PhasePlatform> _platforms = new();
	private readonly List<Area2D> _crystals = new();
	private readonly RandomNumberGenerator _rng = new();

	private int _phase = 0;
	private int _score = 0;
	private int _distanceScore = 0;
	private int _crystalCount = 0;
	private int _bestScore = 0;
	private bool _gameStarted = false;
	private bool _gameOver = false;

	private float _lastPlatformRight = 400f;
	private float _lastPlatformY = 570f;

	public override void _Ready()
	{
		_rng.Randomize();
		ConfigureControls();
		LoadBestScore();
		CreateInterface();
		CreateGameBackground();
		ShowMainMenu();
	}

	// Настройка управления
	private void ConfigureControls()
	{
		AddKeyAction("move_left", Key.A, Key.Left);
		AddKeyAction("move_right", Key.D, Key.Right);
		AddKeyAction("jump", Key.Space);
	}

	private void AddKeyAction(string action, params Key[] keys)
	{
		if (InputMap.HasAction(action))
			InputMap.ActionEraseEvents(action);
		else
			InputMap.AddAction(action);

		foreach (Key key in keys)
		{
			InputEventKey keyEvent = new()
			{
				PhysicalKeycode = key
			};
			InputMap.ActionAddEvent(action, keyEvent);
		}
	}

	// Переключение измерений, перезапуск и возврат в меню
	public override void _Input(InputEvent @event)
	{
		if (@event is not InputEventKey keyEvent || !keyEvent.Pressed || keyEvent.Echo)
			return;

		if (keyEvent.PhysicalKeycode == Key.Q && _gameStarted && !_gameOver)
		{
			_phase = 1 - _phase;
			UpdatePlatforms();
			UpdateInterface();
			GetViewport().SetInputAsHandled();
		}
		else if (keyEvent.PhysicalKeycode == Key.R && _gameOver)
		{
			StartGame();
			GetViewport().SetInputAsHandled();
		}
		else if (keyEvent.PhysicalKeycode == Key.Escape && _gameStarted && !_gameOver)
		{
			ShowMainMenu();
			GetViewport().SetInputAsHandled();
		}
	}

	// Основная игровая физика
	public override void _PhysicsProcess(double delta)
	{
		if (!_gameStarted || _gameOver || !IsInstanceValid(_player))
			return;

		float dt = (float)delta;
		float direction = Input.GetAxis("move_left", "move_right");

		Vector2 velocity = _player.Velocity;
		velocity.X = direction * Speed;
		velocity.Y += Gravity * dt;

		if (Input.IsActionJustPressed("jump") && _player.IsOnFloor())
			velocity.Y = JumpForce;

		_player.Velocity = velocity;
		_player.MoveAndSlide();

		// Фон НЕ перемещается за камерой. Он закреплён на экране в CanvasLayer.
		while (_lastPlatformRight < _player.GlobalPosition.X + 1450f)
			GeneratePlatform();

		RemoveOldPlatforms();
		RemoveOldCrystals();

		_distanceScore = Math.Max(
			_distanceScore,
			Math.Max(0, (int)(_player.GlobalPosition.X / 10f))
		);
		_score = _distanceScore + _crystalCount * 50;
		UpdateInterface();

		if (_player.GlobalPosition.Y > PlayerFallLimit)
			GameOver();
	}

	// -------------------- Интерфейс --------------------

	private void CreateInterface()
	{
		CanvasLayer canvas = new();
		AddChild(canvas);

		Control root = new();
		root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		canvas.AddChild(root);

		// Главное меню
		_mainMenuPanel = CreateFullScreenPanel(root, new Color(0.025f, 0.04f, 0.085f, 1f));
		CreateMenuBackground(_mainMenuPanel);
		CreateLabel(
			_mainMenuPanel,
			"PHASESHIFT",
			new Vector2(200, 105),
			new Vector2(752, 85),
			50,
			new Color(0.45f, 0.85f, 1f)
		);

		_menuBestScoreLabel = CreateLabel(
			_mainMenuPanel,
			"ЛУЧШИЙ РЕЗУЛЬТАТ: 0",
			new Vector2(300, 245),
			new Vector2(552, 35),
			18,
			new Color(1f, 0.78f, 0.35f)
		);

		CreateButton(_mainMenuPanel, "НОВАЯ ИГРА", new Vector2(426, 315), new Vector2(300, 56), StartGame);
		CreateButton(_mainMenuPanel, "УПРАВЛЕНИЕ", new Vector2(426, 385), new Vector2(300, 56), ShowControls);
		CreateButton(_mainMenuPanel, "ВЫХОД", new Vector2(426, 455), new Vector2(300, 56), () => GetTree().Quit());

		CreateLabel(
			_mainMenuPanel,
			"САРКИСЯН НАРЕК КАРЕНОВИЧ",
			new Vector2(200, 585),
			new Vector2(752, 30),
			14,
			new Color(0.55f, 0.62f, 0.72f)
		);

		// Экран управления
		_controlsPanel = CreateFullScreenPanel(root, new Color(0.025f, 0.04f, 0.085f, 1f));
		CreateLabel(
			_controlsPanel,
			"УПРАВЛЕНИЕ",
			new Vector2(200, 90),
			new Vector2(752, 70),
			38,
			new Color(0.45f, 0.85f, 1f)
		);
		CreateLabel(
			_controlsPanel,
			"A / D или стрелки — движение\nПРОБЕЛ — прыжок\nQ — переключение измерения\nESC — вернуться в главное меню\n\nСиние платформы доступны в синем измерении.\nОранжевые платформы доступны в оранжевом измерении.\nСобирай кристаллы: каждый даёт 50 дополнительных очков.",
			new Vector2(190, 190),
			new Vector2(772, 270),
			21,
			Colors.White
		);
		CreateButton(_controlsPanel, "НАЗАД", new Vector2(426, 510), new Vector2(300, 55), ShowMainMenu);

		// Игровой интерфейс
		_hudPanel = new Control();
		_hudPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(_hudPanel);

		_statusLabel = CreateLabel(
			_hudPanel,
			"ОЧКИ: 0",
			new Vector2(20, 15),
			new Vector2(1100, 40),
			23,
			Colors.White,
			HorizontalAlignment.Left
		);
		CreateLabel(
			_hudPanel,
			"A/D или стрелки — движение | ПРОБЕЛ — прыжок | Q — смена измерения | ESC — меню",
			new Vector2(20, 55),
			new Vector2(1100, 30),
			15,
			Colors.LightGray,
			HorizontalAlignment.Left
		);

		// Экран окончания игры
		_gameOverPanel = CreateFullScreenPanel(root, new Color(0.015f, 0.025f, 0.06f, 0.94f));
		CreateLabel(
			_gameOverPanel,
			"ИГРА ОКОНЧЕНА",
			new Vector2(200, 155),
			new Vector2(752, 65),
			38,
			new Color(1f, 0.55f, 0.45f)
		);
		_gameOverLabel = CreateLabel(
			_gameOverPanel,
			"РЕЗУЛЬТАТ: 0",
			new Vector2(250, 245),
			new Vector2(652, 60),
			25,
			Colors.White
		);
		CreateButton(_gameOverPanel, "ПОВТОРИТЬ", new Vector2(426, 365), new Vector2(300, 55), StartGame);
		CreateButton(_gameOverPanel, "В ГЛАВНОЕ МЕНЮ", new Vector2(426, 435), new Vector2(300, 55), ShowMainMenu);

		_mainMenuPanel.Visible = true;
		_controlsPanel.Visible = false;
		_hudPanel.Visible = false;
		_gameOverPanel.Visible = false;
	}

	// Декоративный фон главного меню: два измерения, планеты, звёзды и острова.
	private void CreateMenuBackground(Control parent)
	{
		AddMenuRect(parent, new Vector2(0, 0), new Vector2(576, 648),
			new Color(0.02f, 0.10f, 0.27f, 0.70f));
		AddMenuRect(parent, new Vector2(576, 0), new Vector2(576, 648),
			new Color(0.25f, 0.075f, 0.025f, 0.62f));
		AddMenuRect(parent, new Vector2(330, 55), new Vector2(492, 535),
			new Color(0.015f, 0.025f, 0.065f, 0.58f));

		AddMenuCircle(parent, new Vector2(145, 165), 94,
			new Color(0.12f, 0.38f, 0.88f, 0.82f), 48);
		AddMenuCircle(parent, new Vector2(1010, 165), 82,
			new Color(0.92f, 0.31f, 0.10f, 0.82f), 48);
		AddMenuCircle(parent, new Vector2(115, 135), 78,
			new Color(0.18f, 0.55f, 1.0f, 0.20f), 48);
		AddMenuCircle(parent, new Vector2(990, 145), 65,
			new Color(1.0f, 0.58f, 0.18f, 0.18f), 48);

		AddMenuEllipse(parent, new Vector2(576, 145), 205, 72,
			new Color(0.10f, 0.78f, 1.0f, 0.82f), 5f);
		AddMenuEllipse(parent, new Vector2(576, 145), 178, 58,
			new Color(1.0f, 0.43f, 0.12f, 0.78f), 3f);

		Vector2[] stars =
		{
			new(42, 48), new(95, 285), new(210, 55), new(285, 230),
			new(330, 82), new(405, 42), new(480, 250), new(535, 42),
			new(620, 280), new(700, 60), new(780, 235), new(850, 44),
			new(940, 275), new(1080, 60), new(1110, 310), new(55, 410),
			new(165, 365), new(290, 520), new(875, 510), new(1040, 420),
			new(750, 570), new(460, 585), new(600, 500), new(980, 350)
		};

		foreach (Vector2 star in stars)
		{
			AddMenuRect(parent, star, new Vector2(3, 3),
				new Color(0.70f, 0.88f, 1.0f, 0.86f));
		}

		AddMenuPolygon(parent, new Vector2[]
		{
			new(0, 420), new(205, 420), new(220, 438),
			new(195, 478), new(35, 478), new(15, 450)
		}, new Color(0.055f, 0.13f, 0.29f, 0.95f), 1);
		AddMenuRect(parent, new Vector2(0, 416), new Vector2(205, 7),
			new Color(0.12f, 0.78f, 1.0f, 0.95f));

		AddMenuPolygon(parent, new Vector2[]
		{
			new(930, 430), new(1152, 430), new(1152, 485),
			new(965, 485), new(940, 460)
		}, new Color(0.26f, 0.095f, 0.055f, 0.95f), 1);
		AddMenuRect(parent, new Vector2(930, 426), new Vector2(222, 7),
			new Color(1.0f, 0.48f, 0.13f, 0.95f));

		// Декоративный робот в главном меню.
		Node2D robot = new()
		{
			Position = new Vector2(185, 400),
			Scale = new Vector2(1.65f, 1.65f)
		};
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-9, 0), new(-4, 0), new(-4, 12), new(-12, 12), new(-14, 8)
		}, new Color(0.48f, 0.60f, 0.78f), 1);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(4, 0), new(9, 0), new(14, 8), new(12, 12), new(4, 12)
		}, new Color(0.48f, 0.60f, 0.78f), 1);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-12, -14), new(12, -14), new(11, 3),
			new(7, 8), new(-7, 8), new(-11, 3)
		}, new Color(0.035f, 0.06f, 0.13f), 2);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-9, -12), new(9, -12), new(8, 1),
			new(5, 5), new(-5, 5), new(-8, 1)
		}, new Color(0.88f, 0.93f, 1.0f), 3);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-7, -9), new(7, -9), new(7, 0), new(-7, 0)
		}, new Color(0.02f, 0.07f, 0.16f), 4);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-5, -6), new(-2, -6), new(-2, -3), new(-5, -3)
		}, new Color(0.12f, 0.88f, 1.0f), 5);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(2, -6), new(5, -6), new(5, -3), new(2, -3)
		}, new Color(0.12f, 0.88f, 1.0f), 5);
		parent.AddChild(robot);
	}

	private static void AddMenuRect(Control parent, Vector2 position, Vector2 size, Color color)
	{
		ColorRect rect = new()
		{
			Position = position,
			Size = size,
			Color = color,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		parent.AddChild(rect);
	}

	private static void AddMenuPolygon(Control parent, Vector2[] points, Color color, int zIndex)
	{
		Polygon2D polygon = new()
		{
			Polygon = points,
			Color = color,
			ZIndex = zIndex
		};
		parent.AddChild(polygon);
	}

	private static void AddMenuCircle(Control parent, Vector2 center, float radius, Color color, int pointCount)
	{
		Vector2[] points = new Vector2[pointCount];
		for (int i = 0; i < pointCount; i++)
		{
			float angle = Mathf.Tau * i / pointCount;
			points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
		}
		AddMenuPolygon(parent, points, color, 0);
	}

	private static void AddMenuEllipse(Control parent, Vector2 center, float radiusX, float radiusY, Color color, float width)
	{
		Vector2[] points = new Vector2[65];
		for (int i = 0; i < points.Length; i++)
		{
			float angle = Mathf.Tau * i / (points.Length - 1);
			points[i] = center + new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
		}
		Line2D line = new()
		{
			Points = points,
			Width = width,
			DefaultColor = color,
			Antialiased = true
		};
		parent.AddChild(line);
	}

	private Control CreateFullScreenPanel(Control parent, Color backgroundColor)
	{
		Control panel = new();
		panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		parent.AddChild(panel);

		ColorRect background = new()
		{
			Color = backgroundColor,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		panel.AddChild(background);
		return panel;
	}

	private Label CreateLabel(
		Control parent,
		string text,
		Vector2 position,
		Vector2 size,
		int fontSize,
		Color color,
		HorizontalAlignment alignment = HorizontalAlignment.Center)
	{
		Label label = new()
		{
			Text = text,
			Position = position,
			Size = size,
			HorizontalAlignment = alignment,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		label.AddThemeFontSizeOverride("font_size", fontSize);
		label.AddThemeColorOverride("font_color", color);
		parent.AddChild(label);
		return label;
	}

	private Button CreateButton(Control parent, string text, Vector2 position, Vector2 size, Action action)
	{
		Button button = new()
		{
			Text = text,
			Position = position,
			Size = size,
			FocusMode = Control.FocusModeEnum.All
		};
		button.AddThemeFontSizeOverride("font_size", 19);
		button.Pressed += action;
		parent.AddChild(button);
		return button;
	}

	private void ShowMainMenu()
	{
		ClearGameObjects();
		_gameStarted = false;
		_gameOver = false;
		_mainMenuPanel.Visible = true;
		_controlsPanel.Visible = false;
		_hudPanel.Visible = false;
		_gameOverPanel.Visible = false;

		if (_gameBackground != null && IsInstanceValid(_gameBackground))
			_gameBackground.Visible = false;

		_menuBestScoreLabel.Text = $"ЛУЧШИЙ РЕЗУЛЬТАТ: {_bestScore}";
	}

	private void ShowControls()
	{
		_mainMenuPanel.Visible = false;
		_controlsPanel.Visible = true;
		_hudPanel.Visible = false;
		_gameOverPanel.Visible = false;

		if (_gameBackground != null && IsInstanceValid(_gameBackground))
			_gameBackground.Visible = false;
	}

	private void StartGame()
	{
		ClearGameObjects();

		_phase = 0;
		_score = 0;
		_distanceScore = 0;
		_crystalCount = 0;
		_gameOver = false;
		_gameStarted = true;
		_lastPlatformRight = 400f;
		_lastPlatformY = 570f;

		_mainMenuPanel.Visible = false;
		_controlsPanel.Visible = false;
		_hudPanel.Visible = true;
		_gameOverPanel.Visible = false;

		CreatePlatform(150f, 570f, 500f, -1);
		for (int i = 0; i < 12; i++)
			GeneratePlatform();

		CreatePlayer();

		if (_gameBackground != null && IsInstanceValid(_gameBackground))
			_gameBackground.Visible = true;

		UpdateInterface();
	}

	private void ClearGameObjects()
	{
		foreach (PhasePlatform platform in _platforms)
		{
			if (IsInstanceValid(platform.Body))
				platform.Body.QueueFree();
		}
		_platforms.Clear();

		foreach (Area2D crystal in _crystals)
		{
			if (IsInstanceValid(crystal))
				crystal.QueueFree();
		}
		_crystals.Clear();

		if (_player != null && IsInstanceValid(_player))
			_player.QueueFree();
	}

	private void UpdateInterface()
	{
		if (!IsInstanceValid(_statusLabel))
			return;

		string phaseName = _phase == 0 ? "СИНЕЕ" : "ОРАНЖЕВОЕ";
		_statusLabel.Text = $"ОЧКИ: {_score}     КРИСТАЛЛЫ: {_crystalCount}     ИЗМЕРЕНИЕ: {phaseName} (Q)";
	}

	// Игровой фон на CanvasLayer -1. Он привязан к экрану, а не к камере.
	// TextureRect с KeepAspectCovered заполняет всё окно и не оставляет серых полос.
	private void CreateGameBackground()
	{
		Texture2D? texture = GD.Load<Texture2D>(BackgroundPath);
		if (texture == null)
		{
			GD.PushWarning($"Не найден файл фона: {BackgroundPath}");
			return;
		}

		_backgroundLayer = new CanvasLayer
		{
			Name = "BackgroundLayer",
			Layer = -1
		};
		AddChild(_backgroundLayer);

		_gameBackground = new TextureRect
		{
			Name = "GameBackground",
			Texture = texture,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = false,
			Modulate = new Color(0.78f, 0.82f, 0.90f, 1f)
		};
		_gameBackground.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_backgroundLayer.AddChild(_gameBackground);
	}

	// -------------------- Игровые объекты --------------------

	private void CreatePlayer()
	{
		_player = new CharacterBody2D
		{
			Name = "Player",
			Position = new Vector2(100, 490),
			CollisionLayer = 1u,
			CollisionMask = 1u
		};

		CollisionShape2D collision = new()
		{
			Shape = new RectangleShape2D { Size = new Vector2(30, 44) }
		};
		_player.AddChild(collision);

		Node2D robot = new() { Name = "RobotVisual" };
		_player.AddChild(robot);

		Color outline = new(0.035f, 0.06f, 0.13f);
		Color armor = new(0.88f, 0.93f, 1.0f);
		Color armorShade = new(0.48f, 0.59f, 0.76f);
		Color cyan = new(0.12f, 0.88f, 1.0f);
		Color visor = new(0.025f, 0.07f, 0.16f);
		Color orange = new(1.0f, 0.48f, 0.14f);

		// Ноги и ботинки.
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-10, 7), new(-2, 8), new(-3, 18), new(-12, 19), new(-15, 15)
		}, armorShade, 1);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(2, 8), new(10, 7), new(14, 15), new(11, 19), new(2, 18)
		}, armorShade, 1);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-15, 16), new(-3, 16), new(-2, 21), new(-17, 21)
		}, outline, 2);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(2, 16), new(13, 16), new(17, 21), new(2, 21)
		}, outline, 2);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-14, 19), new(-3, 19), new(-2, 21), new(-15, 21)
		}, cyan, 3);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(3, 19), new(14, 19), new(16, 21), new(3, 21)
		}, cyan, 3);

		// Корпус робота.
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-11, -9), new(-7, -13), new(7, -13), new(12, -8),
			new(10, 8), new(6, 13), new(-7, 13), new(-12, 7)
		}, outline, 2);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-9, -9), new(-6, -11), new(6, -11), new(9, -7),
			new(8, 7), new(5, 10), new(-6, 10), new(-9, 6)
		}, armor, 3);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-5, -4), new(5, -4), new(6, 5), new(-5, 5)
		}, armorShade, 4);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-3, -2), new(3, -2), new(3, 3), new(-3, 3)
		}, cyan, 5);

		// Руки и боковые детали.
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-12, -8), new(-17, -5), new(-18, 5), new(-13, 8), new(-10, 3)
		}, outline, 2);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-13, -6), new(-16, -4), new(-16, 4), new(-12, 6), new(-10, 2)
		}, armorShade, 3);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(12, -8), new(17, -5), new(18, 5), new(13, 8), new(10, 3)
		}, outline, 2);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(13, -6), new(16, -4), new(16, 4), new(12, 6), new(10, 2)
		}, armorShade, 3);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-18, 3), new(-12, 3), new(-11, 8), new(-16, 10), new(-19, 7)
		}, armor, 4);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(12, 3), new(18, 3), new(19, 7), new(16, 10), new(11, 8)
		}, armor, 4);

		// Голова и визор.
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-13, -25), new(-8, -29), new(8, -29), new(14, -24),
			new(15, -12), new(11, -7), new(-10, -7), new(-15, -12)
		}, outline, 5);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-11, -24), new(-7, -27), new(7, -27), new(12, -23),
			new(12, -14), new(9, -10), new(-9, -10), new(-12, -14)
		}, armor, 6);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-10, -23), new(9, -23), new(10, -14), new(7, -12),
			new(-8, -12), new(-10, -15)
		}, visor, 7);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-7, -20), new(-3, -20), new(-3, -15), new(-7, -15)
		}, cyan, 8);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(3, -20), new(7, -20), new(7, -15), new(3, -15)
		}, cyan, 8);

		// Антенна и индикатор.
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-2, -30), new(2, -30), new(2, -34), new(-2, -34)
		}, armorShade, 5);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-3, -37), new(0, -40), new(3, -37), new(0, -34)
		}, orange, 7);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-15, -20), new(-19, -17), new(-19, -12), new(-15, -10)
		}, armorShade, 6);
		AddRobotPolygon(robot, new Vector2[]
		{
			new(-17, -17), new(-14, -17), new(-14, -13), new(-17, -13)
		}, cyan, 7);

		_gameCamera = new Camera2D
		{
			Enabled = true,
			PositionSmoothingEnabled = true,
			PositionSmoothingSpeed = 5f
		};
		_player.AddChild(_gameCamera);
		AddChild(_player);
	}

	private static Polygon2D AddRobotPolygon(Node2D parent, Vector2[] points, Color color, int zIndex)
	{
		Polygon2D polygon = new()
		{
			Polygon = points,
			Color = color,
			ZIndex = zIndex
		};
		parent.AddChild(polygon);
		return polygon;
	}

	// -------------------- Платформы и кристаллы --------------------

	private void CreatePlatform(float centerX, float centerY, float width, int phase)
	{
		bool active = phase == -1 || phase == _phase;
		StaticBody2D body = new()
		{
			Position = new Vector2(centerX, centerY),
			CollisionLayer = active ? 1u : 0u,
			CollisionMask = 1u
		};

		const float height = 20f;
		CollisionShape2D collision = new()
		{
			Shape = new RectangleShape2D { Size = new Vector2(width, height) }
		};
		body.AddChild(collision);

		Polygon2D visual = new()
		{
			Polygon = new Vector2[]
			{
				new(-width / 2f, -height / 2f),
				new(width / 2f, -height / 2f),
				new(width / 2f, height / 2f),
				new(-width / 2f, height / 2f)
			},
			Color = GetPlatformColor(phase, active)
		};
		body.AddChild(visual);
		AddChild(body);

		_platforms.Add(new PhasePlatform
		{
			Body = body,
			Visual = visual,
			Phase = phase,
			Right = centerX + width / 2f
		});
	}

	private Color GetPlatformColor(int phase, bool active)
	{
		if (phase == -1)
			return new Color(0.45f, 0.52f, 0.65f);
		if (phase == 0)
			return active ? new Color(0.1f, 0.8f, 1f) : new Color(0.04f, 0.22f, 0.3f);
		return active ? new Color(1f, 0.48f, 0.12f) : new Color(0.3f, 0.12f, 0.04f);
	}

	private void GeneratePlatform()
	{
		float width = _rng.RandfRange(150f, 220f);
		float gap = _rng.RandfRange(80f, 125f);
		float centerX = _lastPlatformRight + gap + width / 2f;
		float centerY = Mathf.Clamp(_lastPlatformY + _rng.RandfRange(-65f, 65f), 400f, 550f);
		int platformPhase = (int)_rng.RandiRange(0, 1);

		CreatePlatform(centerX, centerY, width, platformPhase);
		if (_rng.Randf() < 0.45f)
			CreateCrystal(centerX, centerY - 48f);

		_lastPlatformRight = centerX + width / 2f;
		_lastPlatformY = centerY;
	}

	private void CreateCrystal(float x, float y)
	{
		Area2D crystal = new()
		{
			Name = "Crystal",
			Position = new Vector2(x, y),
			CollisionLayer = 0u,
			CollisionMask = 1u,
			Monitoring = true,
			Monitorable = true,
			ZIndex = 3
		};

		CollisionShape2D collision = new()
		{
			Shape = new CircleShape2D { Radius = 15f }
		};
		crystal.AddChild(collision);

		Polygon2D visual = new()
		{
			Polygon = new Vector2[]
			{
				new(0, -17), new(12, -5), new(9, 10),
				new(0, 17), new(-9, 10), new(-12, -5)
			},
			Color = new Color(0.15f, 0.92f, 1f),
			ZIndex = 1
		};
		crystal.AddChild(visual);

		crystal.BodyEntered += body =>
		{
			if (body != _player || _gameOver || !IsInstanceValid(crystal))
				return;

			_crystalCount++;
			_score = _distanceScore + _crystalCount * 50;
			_crystals.Remove(crystal);
			crystal.QueueFree();
			UpdateInterface();
		};

		AddChild(crystal);
		_crystals.Add(crystal);
	}

	private void UpdatePlatforms()
	{
		foreach (PhasePlatform platform in _platforms)
		{
			if (!IsInstanceValid(platform.Body) || !IsInstanceValid(platform.Visual))
				continue;

			bool active = platform.Phase == -1 || platform.Phase == _phase;
			platform.Body.CollisionLayer = active ? 1u : 0u;
			platform.Visual.Color = GetPlatformColor(platform.Phase, active);
		}
	}

	private void RemoveOldPlatforms()
	{
		for (int i = _platforms.Count - 1; i >= 0; i--)
		{
			PhasePlatform platform = _platforms[i];
			if (platform.Right < _player.GlobalPosition.X - 900f)
			{
				if (IsInstanceValid(platform.Body))
					platform.Body.QueueFree();
				_platforms.RemoveAt(i);
			}
		}
	}

	private void RemoveOldCrystals()
	{
		for (int i = _crystals.Count - 1; i >= 0; i--)
		{
			Area2D crystal = _crystals[i];
			if (!IsInstanceValid(crystal))
			{
				_crystals.RemoveAt(i);
				continue;
			}

			if (crystal.GlobalPosition.X < _player.GlobalPosition.X - 900f)
			{
				crystal.QueueFree();
				_crystals.RemoveAt(i);
			}
		}
	}

	// -------------------- Завершение игры и рекорд --------------------

	private void GameOver()
	{
		_gameOver = true;
		_gameStarted = false;

		if (_score > _bestScore)
		{
			_bestScore = _score;
			SaveBestScore();
		}

		_gameOverLabel.Text =
			$"РЕЗУЛЬТАТ: {_score}\nКРИСТАЛЛЫ: {_crystalCount}\nЛУЧШИЙ РЕЗУЛЬТАТ: {_bestScore}";
		_hudPanel.Visible = false;
		_gameOverPanel.Visible = true;
	}

	private void LoadBestScore()
	{
		ConfigFile config = new();
		if (config.Load(SavePath) == Error.Ok)
			_bestScore = (int)config.GetValue("record", "best_score", 0).AsInt64();
	}

	private void SaveBestScore()
	{
		ConfigFile config = new();
		config.SetValue("record", "best_score", _bestScore);
		Error result = config.Save(SavePath);
		if (result != Error.Ok)
			GD.PushWarning($"Не удалось сохранить рекорд. Код ошибки: {result}");
	}

	private sealed class PhasePlatform
	{
		public StaticBody2D Body { get; set; } = null!;
		public Polygon2D Visual { get; set; } = null!;
		public int Phase { get; set; }
		public float Right { get; set; }
	}
}
