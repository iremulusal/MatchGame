# Match Game

A classic Match-3 puzzle game built with Unity, inspired by popular titles like Royal Match and Toon Blast.

![Match Game Screenshot](screenshot.png)

## Features

### Core Gameplay
- **Match-3 Mechanics** - Swap adjacent pieces to match 3 or more of the same color
- **2x2 Square Matching** - Match 4 pieces in a square to create Propeller power-up
- **Cascade System** - Automatic chain reactions when pieces fall

### Power-Ups
| Power-Up | How to Create | Effect |
|----------|---------------|--------|
| **Rocket** | Match 4 in a row | Clears entire row or column |
| **Bomb (TNT)** | Match in T or L shape | Explodes 3x3 area |
| **Propeller** | Match 4 in 2x2 square | Flies to random target and destroys it |
| **Light Ball** | Match 5 in a row | Destroys all pieces of selected color |

### Power-Up Combos
- **Rocket + Rocket** → Clears both row and column
- **Rocket + Bomb** → Clears 3 rows and 3 columns
- **Bomb + Bomb** → Mega explosion (9x9 area)
- **Light Ball + Rocket** → All pieces of one color explode as rockets
- **Light Ball + Bomb** → All pieces of one color explode as bombs
- **Light Ball + Light Ball** → Clears entire board

## Art & Design

All visual assets including piece sprites, power-up icons, and UI elements were **custom designed and created from scratch** for this project.

## Performance Optimizations

This project implements several performance optimizations for smooth gameplay:

### Memory Management
- **Sprite Caching System** - Textures are created once at startup and reused
- **Object Pooling** - Pieces and particles are recycled instead of instantiated/destroyed
- **Zero Runtime Allocations** - Pre-allocated collections to avoid GC spikes

### CPU Optimization
- **Throttled Updates** - Particle checks run at 100ms intervals instead of every frame
- **Dirty Flag System** - Only updates when changes occur
- **Efficient Match Detection** - Optimized grid scanning algorithms

### Rendering
- **Shader-based Effects** - Modern visual effects using sprite-based rendering
- **Sorting Layer Management** - Proper draw order for minimal overdraw

## Technical Details

- **Engine:** Unity 6
- **Language:** C# 
- **Architecture:** Component-based with Object Pooling
- **Grid Size:** 8x8 (configurable)

## Project Structure

```
Assets/
├── Scripts/
│   └── Core/
│       ├── PuzzleGrid.cs      # Main game logic
│       ├── PieceView.cs       # Piece visuals & animations
│       ├── PieceData.cs       # ScriptableObject for piece types
│       └── PiecePool.cs       # Object pooling system
├── Sprites/
│   └── Pieces/                # Custom piece artwork
├── Prefabs/
└── Scenes/
```

## Getting Started

1. Clone the repository
```bash
git clone https://github.com/iremulusal/MatchGame.git
```

2. Open with Unity 6 or later

3. Open the main scene from `Assets/Scenes/`

4. Press Play!

## License

This project is for educational and portfolio purposes.

## Author

**İrem Ulusal**

- LinkedIn: [linkedin.com/in/iremulusal](https://www.linkedin.com/in/iremulusal)

## Feedback

For any feedback or questions, feel free to reach out via LinkedIn!
