
using Godot;
using System;
using System.Collections.Generic;

public partial class Main : Node2D
{
	private const float Speed = 310f;
	private const float Gravity = 1200f;
	private const float JumpForce = -480f;

	private CharacterBody2D _player = null!;
	private Camera2D _camera = null!;

	private Label _statusLabel = null!;
	private Label _messageLabel = null!;

	private readonly List<PhasePlatform> _platforms = new();
	private readonly RandomNumberGenerator _rng = new();

	private int _phase = 0;
	private int _score = 0;
	private bool _gameOver = false;

	private float _lastPlatformRight = 400f;
	private float _lastPlatformY = 570f;

	public override void _Ready()
	{
		_rng.Randomize();

		ConfigureControls();
		CreateInterface();
		StartGame();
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

		if (keyEvent.PhysicalKeycode == Key.R && _gameOver)
		{
			StartGame();
		}
	}

	// Основная игровая физика
	public override void _PhysicsProcess(double delta)
	{
		if (_gameOver || !IsInstanceValid(_player))
			return;

		float dt = (float)delta;

		float direction = Input.GetAxis(
			"move_left", "move_right"
		);

		Vector2 velocity = _player.Velocity;

		velocity.X = direction * Speed;
		velocity.Y += Gravity * dt;

		if (Input.IsActionJustPressed("jump") && _player.IsOnFloor())
		{
			velocity.Y = JumpForce;
		}

		_player.Velocity = velocity;
		_player.MoveAndSlide();

		// Генерация новых платформ впереди игрока
		while (_lastPlatformRight < _player.GlobalPosition.X + 1450f)
		{
			GeneratePlatform();
		}

		// Удаление старых платформ
		RemoveOldPlatforms();

		// Подсчет очков
		_score = Math.Max(
			_score,
			Math.Max(0, (int)(_player.GlobalPosition.X / 10f))
		);

		UpdateInterface();

		// Проверка падения
		if (_player.GlobalPosition.Y > 1050f)
		{
			GameOver();
		}
	}

	// Создание интерфейса
	private void CreateInterface()
	{
		CanvasLayer canvas = new();
		AddChild(canvas);

		_statusLabel = new Label
		{
			Position = new Vector2(20, 15),
			Size = new Vector2(850, 40),
			Text = "ОЧКИ: 0"
		};

		_statusLabel.AddThemeFontSizeOverride("font_size", 24);
		_statusLabel.AddThemeColorOverride("font_color", Colors.White);
		canvas.AddChild(_statusLabel);

		Label controlsLabel = new()
		{
			Position = new Vector2(20, 55),
			Size = new Vector2(900, 35),
			Text = "A/D или стрелки — движение | SPACE — прыжок | Q — смена измерения"
		};

		controlsLabel.AddThemeFontSizeOverride("font_size", 16);
		controlsLabel.AddThemeColorOverride("font_color", Colors.LightGray);
		canvas.AddChild(controlsLabel);

		_messageLabel = new Label
		{
			Position = new Vector2(250, 230),
			Size = new Vector2(650, 140),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Text = "ИГРА ОКОНЧЕНА\nНажми R, чтобы начать заново",
			Visible = false
		};

		_messageLabel.AddThemeFontSizeOverride("font_size", 30);
		_messageLabel.AddThemeColorOverride("font_color", Colors.White);
		canvas.AddChild(_messageLabel);
	}

	private void UpdateInterface()
	{
		if (!IsInstanceValid(_statusLabel))
			return;

		string phaseName = _phase == 0 ? "СИНЕЕ" : "ОРАНЖЕВОЕ";

		_statusLabel.Text =
			$"ОЧКИ: {_score}        ИЗМЕРЕНИЕ: {phaseName} (Q)";
	}

	// Создание персонажа
	private void CreatePlayer()
	{
		_player = new CharacterBody2D
		{
			Name = "Player",
			Position = new Vector2(100, 490),
			CollisionLayer = 1,
			CollisionMask = 1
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
			Color = new Color(0.9f, 0.95f, 1f)
		};

		_player.AddChild(visual);

		_camera = new Camera2D
		{
			Enabled = true,
			PositionSmoothingEnabled = true,
			PositionSmoothingSpeed = 5f
		};

		_player.AddChild(_camera);
		AddChild(_player);
	}

	// Создание платформы
	private void CreatePlatform(
		float centerX,
		float centerY,
		float width,
		int phase)
	{
		bool active = phase == -1 || phase == _phase;

		StaticBody2D body = new()
		{
			Position = new Vector2(centerX, centerY),
			CollisionLayer = active ? 1u : 0u,
			CollisionMask = 1u
		};

		float height = 20f;

		CollisionShape2D collision = new()
		{
			Shape = new RectangleShape2D
			{
				Size = new Vector2(width, height)
			}
		};

		body.AddChild(collision);

		Color color;

		if (phase == -1)
			color = new Color(0.45f, 0.52f, 0.65f);
		else if (phase == 0)
			color = new Color(0.1f, 0.8f, 1f);
		else
			color = new Color(1f, 0.48f, 0.12f);

		if (!active && phase != -1)
			color = color.Darkened(0.7f);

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

	// Процедурная генерация платформ
	private void GeneratePlatform()
	{
		float width = _rng.RandfRange(150f, 220f);
		float gap = _rng.RandfRange(80f, 125f);

		float centerX =
			_lastPlatformRight + gap + width / 2f;

		float centerY = Mathf.Clamp(
			_lastPlatformY + _rng.RandfRange(-65f, 65f),
			400f,
			550f
		);

		int platformPhase = (int)_rng.RandiRange(0, 1);

		CreatePlatform(
			centerX,
			centerY,
			width,
			platformPhase
		);

		_lastPlatformRight = centerX + width / 2f;
		_lastPlatformY = centerY;
	}

	// Обновление доступности платформ
	private void UpdatePlatforms()
	{
		foreach (PhasePlatform platform in _platforms)
		{
			bool active =
				platform.Phase == -1 ||
				platform.Phase == _phase;

			platform.Body.CollisionLayer = active ? 1u : 0u;

			if (platform.Phase == 0)
				platform.Visual.Color = active
					? new Color(0.1f, 0.8f, 1f)
					: new Color(0.04f, 0.22f, 0.3f);

			if (platform.Phase == 1)
				platform.Visual.Color = active
					? new Color(1f, 0.48f, 0.12f)
					: new Color(0.3f, 0.12f, 0.04f);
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
				platform.Body.QueueFree();
				_platforms.RemoveAt(i);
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

		if (IsInstanceValid(_player))
			_player.QueueFree();

		_phase = 0;
		_score = 0;
		_gameOver = false;

		_lastPlatformRight = 400f;
		_lastPlatformY = 570f;

		if (IsInstanceValid(_messageLabel))
			_messageLabel.Visible = false;

		// Стартовая нейтральная платформа
		CreatePlatform(150f, 570f, 500f, -1);

		// Создание начального участка уровня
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
			$"ИГРА ОКОНЧЕНА\nТВОЙ РЕЗУЛЬТАТ: {_score}\nНажми R для перезапуска";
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
