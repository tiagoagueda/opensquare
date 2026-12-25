# Tunnels lane "look" (#1679)

## For any system with a bore: `ITunnelBores`

`Assets/OpenSquare/Core/Underground/TunnelBores.cs` and `TunnelBoreRegistry.cs`, Unity-free. Whoever has tunnels
says what they are; the look lane draws the entrance, the hole in the ground, the inside and its darkness, and lets
the camera in. Nothing else is needed.

```csharp
sealed class FunicularBores : ITunnelBores
{
    public uint BoresVersion => /* changes when the bores do */;
    public void AddBores(List<TunnelBore> into) { /* the same object for a bore that has not changed */ }
}
TunnelBoreRegistry.Register(new FunicularBores());   // once, main thread
```

One `TunnelBore` is one tube between two ends:

| Field | What |
|---|---|
| `Path` | the running surface along that bore's own middle (top of rails, path, water), world metres |
| `Outline` | `BoreOutline.Round`, `.Box`, `.Arched`, or `BoreOutline.Of(TunnelSection)`; heights are above the running surface |
| `Lining`, `Use` | wall thickness; what runs inside |
| `Start`, `End` | `TunnelMouth.Opens(kind, hood)` where it comes out; leave the default where it goes on underground (ends within 5 m of each other are joined by themselves) |
| `Tunnel` | the same number on bores that come out side by side, so they get one entrance; 0 for none |
| `FloorLevel` | the flat floor drawn, against the running surface (a canal: minus its depth) |
| `WalkwayLeft/Right/Width/Height` | raised walkways, stairs or a towpath along the walls |
| `Lit`, `LampSpacing` | whether the lamps burn, metres between them (0: no lamps) |
| `RingLength` | joints of a bored lining; 0 for a smooth wall |
| `Gaps` | stretches without lining: a station box or chamber drawn by others |

Do not change a `TunnelBore` after handing it over: make a new one and change `BoresVersion`.
