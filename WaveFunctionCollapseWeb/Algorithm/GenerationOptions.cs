namespace WaveFunctionCollapseWeb.Algorithm;

public enum TileInstructionMode { TileByTile, Directional, Weight }
public enum CollapseStrategy { Entropy, Random, Sequential }
public enum RecoveryStrategy { Restart, Backtracking }

public sealed record GenerationOptions(
    TileInstructionMode Instructions = TileInstructionMode.TileByTile,
    CollapseStrategy Collapse = CollapseStrategy.Entropy,
    RecoveryStrategy Recovery = RecoveryStrategy.Restart,
    int BacktrackLimit = 100,
    bool CaptureTrace = false);
