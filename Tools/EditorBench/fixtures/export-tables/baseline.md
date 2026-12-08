# Bench record

## Devices

|  | North lab | South lab |
| --- | --- | --- |
| Phone A | build 12 | build 13 |
| Phone B | build 7 | build 7 |

## Cards

| No. | Card | Plan | Place | State | Cases |
| --- | --- | --- | --- | --- | --- |
| 1 | **card-0001** | basic | north | on | all |
| 2 | **card-0002** | basic | north | off | all |
| 3 | card-0003 | plus | south | on | calls only |
| 4 | card-0004 | plus | south | on | calls only |
| 5 | card-0005 | plus | south | off |  |
| 6 |  | plus | south | on | messages |
| 7 |  | plus | south | on | messages |
| 8 |  | plus | south | off | all |
|  |  |  |  |  |  |
|  | spare | *31# | north |  |  |
|  | spare | *32# | north |  |  |
|  | old | none | south |  |  |
|  | old | none | south |  |  |
|  | lost | none | south |  |  |
|  | lost | none | south |  |  |

## Interfaces

| No. | Interface | Carries | Look at |
| --- | --- | --- | --- |
| ① | A — B／C — D | signalling | set-up，200 OK（answer）、BYE |
| ② | D ↔ E | HTTP/2 | events（start、stop）／results |
| ③ | E ↔ F | HTTP/2 | old note to drop |

### One system

| System | Calls | Notes |
| --- | --- | --- |
| North | **Noise AS**：③⑦<br>**Mixer**：⑥⑦ | first line<br/>second line |
| South | **Noise AS**：③ | one line |

| South set |  |  |
| --- | --- | --- |
|  |  |  |
|  |  |  |

### Capture

Old introduction of the capture section, to be written again.

| Step | Tool |
| --- | --- |
| one | old tool |
| two | old tool |

- old point one
- old point two

#### Old identifiers

| Id | Where |
| --- | --- |
| alpha | header |

## Retired

This table is deleted whole in the current text.

| Retired | Since |
| --- | --- |
| thing one | spring |
| thing two | autumn |

## West

| Item | Value |
| --- | --- |
| last | table |

```
| not | a table |
| --- | --- |
```
