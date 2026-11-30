using Godot;
using System;
using System.Collections.Generic;

public partial class Main : Node2D
{
	private const float Speed = 310f;
	private const float Gravity = 1200f;
	private const float JumpForce = -480f;
	private const float PlayerFallLimit = 1050f;

	private CharacterBody2D _player = null!;
	private Label _statusLabel = null!;
	private Label _messageLabel = null!;

	private readonly List<PhasePlatform> _platforms = new();
	private readonly List<Area2D> _crystals = new();
	private readonly RandomNumberGenerator _rng = new();

	private int _phase = 0; // 0 — синее измерение, 1 — оранжевое
	private int _score = 0;
	private int _distanceScore = 0;
	private int _crystalCount = 0;
	private bool _gameOver = false;

	private float _lastPlatformRight = 400f;
	private float _lastPlatformY = 570f;

	public override void _Ready()
	{
		_rng.Randomize();
		ConfigureControls();
		CreateInterface();
		StartGame();
		QueueRedraw();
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

	// Переключение измерений и перезапуск
	public override void _Input(InputEvent @event)
	{
		if (@event is not InputEventKey keyEvent ||
			!keyEvent.Pressed || keyEvent.Echo)
			return;

		if (keyEvent.PhysicalKeycode == Key.Q && !_gameOver)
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
	}

	// Основная игровая физика
	public override void _PhysicsProcess(double delta)
	{
		if (_gameOver || !IsInstanceValid(_player))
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

		// Создаём платформы впереди персонажа
		while (_lastPlatformRight < _player.GlobalPosition.X + 1450f)
			GeneratePlatform();

		RemoveOldPlatforms();
		RemoveOldCrystals();

		// Очки за пройденное расстояние плюс бонусы за кристаллы
		_distanceScore = Math.Max(
			_distanceScore,
			Math.Max(0, (int)(_player.GlobalPosition.X / 10f))
		);
		_score = _distanceScore + _crystalCount * 50;
		UpdateInterface();

		if (_player.GlobalPosition.Y > PlayerFallLimit)
			GameOver();
	}

	// Создание интерфейса
	private void CreateInterface()
	{
		CanvasLayer canvas = new();
		AddChild(canvas);

		_statusLabel = new Label
		{
			Position = new Vector2(20, 15),
			Size = new Vector2(1100, 40),
			Text = "ОЧКИ: 0"
		};
		_statusLabel.AddThemeFontSizeOverride("font_size", 24);
		_statusLabel.AddThemeColorOverride("font_color", Colors.White);
		canvas.AddChild(_statusLabel);

		Label controlsLabel = new()
		{
			Position = new Vector2(20, 55),
			Size = new Vector2(1100, 35),
			Text = "A/D или стрелки — движение | ПРОБЕЛ — прыжок | Q — смена измерения"
		};
		controlsLabel.AddThemeFontSizeOverride("font_size", 16);
		controlsLabel.AddThemeColorOverride("font_color", Colors.LightGray);
		canvas.AddChild(controlsLabel);

		_messageLabel = new Label
		{
			Position = new Vector2(250, 210),
			Size = new Vector2(650, 180),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Text = "ИГРА ОКОНЧЕНА\nНажми R, чтобы начать заново",
			Visible = false
		};
		_messageLabel.AddThemeFontSizeOverride("font_size", 30);
		_messageLabel.AddThemeColorOverride("font_color", Colors.White);
		canvas.AddChild(_messageLabel);

		UpdateInterface();
	}

	private void UpdateInterface()
	{
		if (!IsInstanceValid(_statusLabel))
			return;

		string phaseName = _phase == 0 ? "СИНЕЕ" : "ОРАНЖЕВОЕ";
		_statusLabel.Text =
			$"ОЧКИ: {_score}     КРИСТАЛЛЫ: {_crystalCount}     ИЗМЕРЕНИЕ: {phaseName} (Q)";
	}

	// Создание персонажа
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
			Shape = new RectangleShape2D
			{
				Size = new Vector2(28, 44)
			}
		};
		_player.AddChild(collision);

		Polygon2D visual = new()
		{
			Polygon = new Vector2[]
			{
				new(-14, -22),
				new(14, -22),
				new(14, 22),
				new(-14, 22)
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

	// Создание платформы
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
			Shape = new RectangleShape2D
			{
				Size = new Vector2(width, height)
			}
		};
		body.AddChild(collision);

		Color color = GetPlatformColor(phase, active);
		Polygon2D visual = new()
		{
			Polygon = new Vector2[]
			{
				new(-width / 2f, -height / 2f),
				new(width / 2f, -height / 2f),
				new(width / 2f, height / 2f),
				new(-width / 2f, height / 2f)
			},
			Color = color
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
			return active
				? new Color(0.1f, 0.8f, 1f)
				: new Color(0.04f, 0.22f, 0.3f);

		return active
			? new Color(1f, 0.48f, 0.12f)
			: new Color(0.3f, 0.12f, 0.04f);
	}

	// Процедурная генерация платформ и кристаллов
	private void GeneratePlatform()
	{
		float width = _rng.RandfRange(150f, 220f);
		float gap = _rng.RandfRange(80f, 125f);
		float centerX = _lastPlatformRight + gap + width / 2f;
		float centerY = Mathf.Clamp(
			_lastPlatformY + _rng.RandfRange(-65f, 65f),
			400f,
			550f
		);

		int platformPhase = (int)_rng.RandiRange(0, 1);
		CreatePlatform(centerX, centerY, width, platformPhase);

		// Не на каждой платформе появляется кристалл
		if (_rng.Randf() < 0.45f)
			CreateCrystal(centerX, centerY - 48f);

		_lastPlatformRight = centerX + width / 2f;
		_lastPlatformY = centerY;
	}

	// Создание собираемого кристалла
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
			Shape = new CircleShape2D
			{
				Radius = 15f
			}
		};
		crystal.AddChild(collision);

		Polygon2D visual = new()
		{
			Polygon = new Vector2[]
			{
				new(0, -17),
				new(12, -5),
				new(9, 10),
				new(0, 17),
				new(-9, 10),
				new(-12, -5)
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

	// Обновление доступности платформ при смене измерения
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

	// Удаление платформ позади игрока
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

	// Удаление кристаллов, оставшихся далеко позади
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

	// Начало или перезапуск игры
	private void StartGame()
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

		_phase = 0;
		_score = 0;
		_distanceScore = 0;
		_crystalCount = 0;
		_gameOver = false;
		_lastPlatformRight = 400f;
		_lastPlatformY = 570f;

		if (IsInstanceValid(_messageLabel))
			_messageLabel.Visible = false;

		// Стартовая нейтральная платформа
		CreatePlatform(150f, 570f, 500f, -1);

		// Начальный участок уровня
		for (int i = 0; i < 12; i++)
			GeneratePlatform();

		CreatePlayer();
		UpdateInterface();
	}

	private void GameOver()
	{
		_gameOver = true;
		_messageLabel.Visible = true;
		_messageLabel.Text =
			$"ИГРА ОКОНЧЕНА\nТВОЙ РЕЗУЛЬТАТ: {_score}\nКРИСТАЛЛЫ: {_crystalCount}\nНажми R для перезапуска";
	}

	// Фон игрового мира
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
			DrawCircle(
				new Vector2(x, y),
				2f,
				new Color(0.45f, 0.65f, 0.85f, 0.55f)
			);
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
