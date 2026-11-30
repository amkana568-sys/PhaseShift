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

	private CharacterBody2D _player = null!;
	private Label _statusLabel = null!;
	private Label _gameOverLabel = null!;
	private Label _menuBestScoreLabel = null!;

	private Control _mainMenuPanel = null!;
	private Control _controlsPanel = null!;
	private Control _hudPanel = null!;
	private Control _gameOverPanel = null!;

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
		ShowMainMenu();
		QueueRedraw();
	}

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
		CreateLabel(_mainMenuPanel, "PHASESHIFT", new Vector2(200, 105), new Vector2(752, 85), 50, color: new Color(0.45f, 0.85f, 1f));
		CreateLabel(_mainMenuPanel, "Платформер с двумя измерениями", new Vector2(200, 185), new Vector2(752, 42), 22, Colors.LightGray);

		_menuBestScoreLabel = CreateLabel(_mainMenuPanel, "ЛУЧШИЙ РЕЗУЛЬТАТ: 0", new Vector2(300, 245), new Vector2(552, 35), 18, new Color(1f, 0.78f, 0.35f));

		CreateButton(_mainMenuPanel, "НОВАЯ ИГРА", new Vector2(426, 315), new Vector2(300, 56), StartGame);
		CreateButton(_mainMenuPanel, "УПРАВЛЕНИЕ", new Vector2(426, 385), new Vector2(300, 56), ShowControls);
		CreateButton(_mainMenuPanel, "ВЫХОД", new Vector2(426, 455), new Vector2(300, 56), () => GetTree().Quit());

		CreateLabel(_mainMenuPanel, "САРКИСЯН НАРЕК КАРЕНОВИЧ", new Vector2(200, 585), new Vector2(752, 30), 14, new Color(0.55f, 0.62f, 0.72f));

		// Экран управления
		_controlsPanel = CreateFullScreenPanel(root, new Color(0.025f, 0.04f, 0.085f, 1f));
		CreateLabel(_controlsPanel, "УПРАВЛЕНИЕ", new Vector2(200, 90), new Vector2(752, 70), 38, new Color(0.45f, 0.85f, 1f));
		CreateLabel(
			_controlsPanel,
			"A / D или стрелки — движение\nПРОБЕЛ — прыжок\nQ — переключение измерения\nESC — вернуться в главное меню\n\nСиние платформы доступны в синем измерении.\nОранжевые платформы доступны в оранжевом измерении.\nСобирай кристаллы: каждый даёт 50 дополнительных очков.",
			new Vector2(190, 190), new Vector2(772, 270), 21, Colors.White
		);
		CreateButton(_controlsPanel, "НАЗАД", new Vector2(426, 510), new Vector2(300, 55), ShowMainMenu);

		// Игровой интерфейс
		_hudPanel = new Control();
		_hudPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(_hudPanel);

		_statusLabel = CreateLabel(_hudPanel, "ОЧКИ: 0", new Vector2(20, 15), new Vector2(1100, 40), 23, Colors.White, HorizontalAlignment.Left);
		CreateLabel(_hudPanel, "A/D или стрелки — движение | ПРОБЕЛ — прыжок | Q — смена измерения | ESC — меню", new Vector2(20, 55), new Vector2(1100, 30), 15, Colors.LightGray, HorizontalAlignment.Left);

		// Экран окончания игры
		_gameOverPanel = CreateFullScreenPanel(root, new Color(0.015f, 0.025f, 0.06f, 0.94f));
		CreateLabel(_gameOverPanel, "ИГРА ОКОНЧЕНА", new Vector2(200, 155), new Vector2(752, 65), 38, new Color(1f, 0.55f, 0.45f));
		_gameOverLabel = CreateLabel(_gameOverPanel, "РЕЗУЛЬТАТ: 0", new Vector2(250, 245), new Vector2(652, 60), 25, Colors.White);
		CreateButton(_gameOverPanel, "ПОВТОРИТЬ", new Vector2(426, 365), new Vector2(300, 55), StartGame);
		CreateButton(_gameOverPanel, "В ГЛАВНОЕ МЕНЮ", new Vector2(426, 435), new Vector2(300, 55), ShowMainMenu);

		_mainMenuPanel.Visible = true;
		_controlsPanel.Visible = false;
		_hudPanel.Visible = false;
		_gameOverPanel.Visible = false;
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
		_menuBestScoreLabel.Text = $"ЛУЧШИЙ РЕЗУЛЬТАТ: {_bestScore}";
	}

	private void ShowControls()
	{
		_mainMenuPanel.Visible = false;
		_controlsPanel.Visible = true;
		_hudPanel.Visible = false;
		_gameOverPanel.Visible = false;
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

		if (IsInstanceValid(_player))
			_player.QueueFree();
	}

	private void UpdateInterface()
	{
		if (!IsInstanceValid(_statusLabel))
			return;

		string phaseName = _phase == 0 ? "СИНЕЕ" : "ОРАНЖЕВОЕ";
		_statusLabel.Text = $"ОЧКИ: {_score}     КРИСТАЛЛЫ: {_crystalCount}     ИЗМЕРЕНИЕ: {phaseName} (Q)";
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
			Shape = new RectangleShape2D { Size = new Vector2(28, 44) }
		};
		_player.AddChild(collision);

		Polygon2D visual = new()
		{
			Polygon = new Vector2[]
			{
				new(-14, -22), new(14, -22), new(14, 22), new(-14, 22)
			},
			Color = new Color(0.9f, 0.95f, 1f),
			ZIndex = 5
		};
		_player.AddChild(visual);

		Camera2D camera = new()
		{
			Enabled = true,
			PositionSmoothingEnabled = true,
			PositionSmoothingSpeed = 5f
		};
		_player.AddChild(camera);
		AddChild(_player);
	}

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

		_gameOverLabel.Text = $"РЕЗУЛЬТАТ: {_score}\nКРИСТАЛЛЫ: {_crystalCount}\nЛУЧШИЙ РЕЗУЛЬТАТ: {_bestScore}";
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

	public override void _Draw()
	{
		DrawRect(
			new Rect2(-10000, -3000, 30000, 10000),
			new Color(0.035f, 0.055f, 0.10f)
		);

		for (int i = 0; i < 45; i++)
		{
			float x = -3000 + i * 570;
			float y = 80 + (i * 137) % 850;
			DrawCircle(new Vector2(x, y), 2f, new Color(0.45f, 0.65f, 0.85f, 0.55f));
		}
	}

	private sealed class PhasePlatform
	{
		public StaticBody2D Body { get; set; } = null!;
		public Polygon2D Visual { get; set; } = null!;
		public int Phase { get; set; }
		public float Right { get; set; }
	}
}
