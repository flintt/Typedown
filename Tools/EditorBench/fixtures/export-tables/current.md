# Bench record

## Devices

|  | North lab | South lab | East lab |
| --- | --- | --- | --- |
| Phone A | build 12 | build 14 | build 1 |
| Phone B | build 7 | build 7 | build 2 |
| Phone C | build 9 | build 9 | build 3 |

## Cards

| No. | Card | Plan | Place | State | Cases |
| --- | --- | --- | --- | --- | --- |
| 1 | **card-0001** | basic | north | on | all |
| 3 | card-0003 | plus | south | on | calls and messages |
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
|  | found | none | north |  |  |

**What to write down for each card**

| Write down | Used for |
| --- | --- |
| Whether it is on | 5.1、9.1（automatic） |
| Its number（or id） | telling the captures apart |

## Interfaces

| No. | Interface | Carries | Look at |
| --- | --- | --- | --- |
| ① | A — B／C — D | signalling | set-up，200 OK（answer）、BYE |
| ② | D ↔ E | HTTP/2 | events（start、stop、pause）／results |

### One system

| System | Calls | Notes |
| --- | --- | --- |
| North | **Noise AS**：③⑦<br>**Mixer**：⑥⑦<br>**Relay**：⑧ | first line<br/>second line, longer |
| South | **Noise AS**：③ | one line |

| South set |  |  |
| --- | --- | --- |
|  |  |  |
|  |  |  |

### Capture

**Direction one：from the phone**

| Step       | Tool          | Filter     |
| ---------- | ------------- | ---------- |
| first      | new tool      | by number  |
| second     | new tool      | by id      |
| third      | another tool  |            |

1. keep the clock the same
2. write the card's number in the file name

#### Identifiers to tell the captures apart

| Id    | Where          |
| ----- | -------------- |
| alpha | header         |
| beta  | first message  |

- ask the north lab about beta
- ask the south lab about gamma

## West

| Item | Value |
| --- | --- |
| last | table |

```
| not | a table |
| --- | --- |
```
