"""Run isolated, deterministic 6502 routines on synthetic inputs. No game session or saves."""
import argparse
import json
import sys
from pathlib import Path
from time import perf_counter

from read_rules import PAGE, block, read_prg

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / "tests/BawangHD.Tests/RomResults.json"
sys.path.insert(0, str(ROOT / ".tools/rom-check"))
from py65.devices.mpu6502 import MPU


def probe(prg, a_bank, c_bank, *, bank_switch=False):
    mem = bytearray(65536)
    for address, bank in ((0xA000, a_bank), (0xC000, c_bank), (0xE000, 0x1F)):
        mem[address:address+PAGE] = block(prg, bank, address, PAGE)
    cpu = MPU(memory=mem)

    def run(entry, *stops, x=0, y=0):
        cpu.reset()
        cpu.pc = entry
        cpu.x = x
        cpu.y = y
        for _ in range(40000):
            pc = cpu.pc
            if pc in stops:
                return pc
            # F237 swaps the A000/C000 pair, F25F selects a terrain page at 8000.
            if bank_switch and pc in (0xF24A, 0xF265):
                base, count = (0xA000, 2) if pc == 0xF24A else (0x8000, 1)
                for i in range(count):
                    dst = base + PAGE*i
                    mem[dst:dst+PAGE] = block(prg, (cpu.y+i) & 31, dst, PAGE)
            if pc < 0xA000 or not mem[pc]:
                raise ValueError(f"Invalid instruction address {pc:04X}")
            cpu.step()
        raise ValueError(f"Instruction limit at {cpu.pc:04X}")
    return mem, run


def dates(prg):
    m, run = probe(prg, 0x19, 0x1C)
    for month in range(12):
        for slot in (5, 6):
            m[0x6F00], m[0x6F01], m[0x6F04] = 94, month, slot
            # Stop before the monthly event dispatcher or ordinary faction selection.
            run(0xA046, 0xA068, 0xA06B)
            yield [month, slot, m[0x6F00], m[0x6F01], m[0x6F04]]


def transitions(prg):
    m, run = probe(prg, 0x1B, 0x1C)
    for faction in range(7):
        m[0x6F03] = faction
        for cities in (29, 30):
            for i in range(30):
                m[0x6000+i*32] = 0x80 | (faction if i < cities else 7)
            for orders in (0, 1, 127, 128, 255):
                m[0x400], m[0x401], m[0x6F05] = 0, 0, orders
                dest = run(0xA09A, 0xA0AF, 0xA0C4, 0xA0C7)
                if m[0x11] != cities:
                    raise ValueError("Unexpected ownership count")
                yield [faction, cities, orders, m[0x400], int(dest == 0xA0C7)]


def reports(prg):
    for faction in range(7):
        m, run = probe(prg, 0x1B, 0x1C)
        # Separate from live RAM. One unnamed governor per city plus a tied adviser.
        ruler = 131
        base = 0x6F07+8*faction
        m[0xEE:0xF0] = base.to_bytes(2, "little")
        m[base] = ruler
        m[0x6F00:0x6F04] = bytes((94+faction*11, faction, faction%3, faction))
        for i in range(30):
            city = 0x6000+i*32
            m[city] = faction
            m[city+11] = 10+15*faction
            m[city+17:city+27] = bytes([ruler if i == 0 else i+20]+[255]*9)
            m[0x63C3+12*(i+20)] = 10+15*faction
        m[0x6000+29*32+18] = 7
        m[0x63C3+12*7] = 10+15*faction
        m[0x63C2+12*25] = m[0x63C2+12*7] = 95
        # Use the map dispatcher itself. EADE jumps via the inline tables for 0400 and 0401.
        m[0x6F05] = faction
        run(0xA01F, 0xA0AF)
        if (m[0x400], m[0x401], m[0x11]) != (15, 0, 30):
            raise ValueError("Final city did not enter report")
        run(0xA01F, 0xEE4A)
        # Apply the bank pair selected by F237. The isolated CPU has no hardware mapper.
        entry = int.from_bytes(m[0x5B:0x5D], "little")
        if (entry, m[0xE2], m[0xE3]) != (0xA01E, 0x39, 0x3A):
            raise ValueError("Unexpected ending bank or entry")
        for addr, selector in ((0xA000, 0xE2), (0xC000, 0xE3)):
            m[addr:addr+PAGE] = block(prg, m[selector] & 31, addr, PAGE)
        run(entry, 0xC599)
        m[0x7E] = 1
        run(entry, 0xC5BE)
        m[0x7E] = 0
        run(entry, 0xC5CB)
        # Skip drawing the adviser and portrait, keep the actual phase changes and readiness checks.
        run(0xC5D2, 0xF282)
        run(entry, 0xCE1F)
        for left, right in ((0, 255), (255, 0), (255, 255)):
            m[0x300], m[0x304] = left, right
            ready = run(0xC5EF, 0xC625, 0xC5FD) == 0xC5FD
            if ready != (left == right == 255):
                raise ValueError("Incorrect report readiness")
        m[0x81] = 0
        run(0xC600, 0xC625)
        if m[0x541] or m[0x401] != 2:
            raise ValueError("Premature ending")
        m[0x81] = 1
        run(0xC600, 0xC625)
        values = [int.from_bytes(m[p:p+3], "little") for p in (0x42F, 0x432, 0x44C, 0x44F, 0x435)]
        yield [faction, m[0x42C], m[0x42D], *values, m[0x541], m[0x400], m[0x401], m[0x300], m[0x304]]


def commander_exit(prg):
    # BC30 starts just after BC11 finds an open position. DD72 dispatches
    # the result after the selected unit has been moved into the city.
    for slot in range(20):
        m, run = probe(prg, 0x0C, 0x0D)
        city, officer = 11, 131
        target = 0x6000 + city * 32
        m[0], m[1], m[target] = target & 255, target >> 8, 2
        m[0x509], m[0x50B], m[0x52B], m[0x52C] = slot, city, 255, 255
        m[0x664], m[0x66E], m[0x632] = 7, 8, 128
        m[0x664+slot] = officer
        run(0xBC30, 0xBC92, y=17)
        m[0x500], m[0x501], m[0x514] = 8, 16, 255
        run(0xDD72, 0xDDAB, 0xDDB6)
        yield [slot, m[0x500], m[0x501], m[0x514], m[0x52B], m[0x52C],
               m[0x664+slot], m[0x628+slot], m[target+17]]


def retreat_routes(prg):
    # CD6F calls BB84 and scans capacity backwards. Keep full cities in
    # the list and use the actual BA04/BC2A path for the first free seat.
    for city in range(30):
        for side in (0, 1):
            for case in range(5):
                m, run = probe(prg, 0x0c, 0x0d, bank_switch=True)
                m[0x507], m[0x50b], m[0x50e] = 0x24, 0x11 if side else 2, city
                faction = 2 if side else 4
                last = min(block(prg, 0x10, 0x9d72+8*city, 8))
                for i in range(30):
                    owner = (0, faction, faction, (7, 0, faction)[i % 3], faction)[case]
                    size = 0 if owner == 7 else (1, 10, 9, i % 11, 9 if i == last else 10)[case]
                    ptr = 0x6000+32*i
                    m[ptr] = owner
                    m[ptr+17:ptr+27] = bytes(list(range(20, 20+size))+[255]*(10-size))
                dest = run(0xcd6f, 0xcd93, 0xcd9c)
                count = m[0x50a]
                routes = [(m[0x42c+i], m[0x550+i]) for i in range(count)]
                chosen = -1
                for i, (target, size) in enumerate(routes):
                    if run(0xba04, 0xba0f, 0xba1a, y=i) == 0xba1a:
                        chosen = i
                        break
                if chosen >= 0:
                    slot = 10*side
                    m[0x509], m[0x664+slot], m[0x628+slot] = slot, 51, 128*side
                    m[0x51e+side] = 1
                    run(0xbc2a, 0xbc92)
                    if not (m[0x6000+32*target] == faction and m[0x6000+32*target+17+size] == 51):
                        raise ValueError("Unexpected retreat destination")
                    if not ((m[0x52b], m[0x52c], m[0x664+slot]) == (51, target, 255)):
                        raise ValueError("Unexpected withdrawing unit")
                    m[0x50b] = 0x11 if side else 2
                    after = run(0xcd6f, 0xcd93, 0xcd9c)
                    if case == 4 and after != 0xcd9c:
                        raise ValueError("Last seat should end the dispatch choices")
                seats = sum(10-m[0x550+i] for i in range(m[0x50a]))
                yield [city, side, case, int(dest == 0xcd93), chosen, seats, *[n for pair in routes for n in pair]]


def withdrawals(prg):
    m, run = probe(prg, 0x0E, 0x0D)
    for side in (0, 1):
        for health in (0, 1, 40):
            m[0x541], m[0x545] = 4, side
            m[0x5AC] = m[0x5B7] = 60
            m[0x5AC+11*side] = health
            m[0x515] = m[0x517] = 1
            stage = run(0xA49C, 0xA4A1, 0xA4B1)
            if stage == 0xA4B1:
                run(0xA4C9, 0xA4CC)  # separate post-confirmation branch
            yield [side, health, m[0x541], m[0x515], m[0x517]]


def casualties(prg):
    m, run = probe(prg, 0x0C, 0x0D)
    # 0D:CB6E scans all 20 slots, using the high bit of 0628,Y for side.
    for defense, attack in ((0, 0), (1, 1), (101, 256), (999, 1000), (1000, 999)):
        m[0x664:0x678] = bytes([255]*20)
        m[0x51A:0x520] = bytes([0x84, 3, 0x20, 3, 1, 1])  # 900/800 troops, one officer each
        for side, soldiers in enumerate((defense, attack)):
            if not soldiers:
                continue
            slot = 9+10*side
            m[0x628+slot], m[0x664+slot] = side << 7, slot
            p = 0x63C8+12*slot
            m[p:p+2] = (soldiers | 0xFC00).to_bytes(2, "little")
        run(0xCB6E, 0xCC28)
        yield [defense, attack, int.from_bytes(m[0x51A:0x51C], "little"),
               int.from_bytes(m[0x51C:0x51E], "little"), m[0x51E], m[0x51F]]


def injury_rolls(prg):
    m, run = probe(prg, 0x0E, 0x0D)
    for side in (0, 1):
        histogram = [0]*15
        for cursor in range(256):
            m[0x50], m[0x545], m[0x541] = cursor, side, 3
            m[0x5AC], m[0x5B7] = 60, 60
            if run(0xA41B, 0xA424, 0xA44A) == 0xA44A:
                run(0xA44D, 0xA46C, 0xA487)  # omit only the message renderer
            if m[0x5AC+11*(1-side)] != 60:
                raise ValueError("Wrong officer injured")
            histogram[60-m[0x5AC+11*side]] += 1
        yield [side, *histogram]


def income(prg):
    m, run = probe(prg, 0x19, 0x1A)
    # Both routines start with city 29. Stop before the loop advances to city 28.
    city = 0x6000+29*32
    def word(offset, value):
        m[city+offset:city+offset+2] = value.to_bytes(2, "little")
    for setting in range(3):
        m[0x6F02] = setting
        for control in (0, 50, 51, 70, 71, 80, 81, 90, 91, 99, 100):
            for pop, industry, land, gold, rice in (
                    (537, 117, 214, 501, 244), (999, 999, 998, 9900, 9999),
                    (1, 11, 29, 0, 0), (9999, 999, 997, 2100, 435)):
                word(2, gold)
                word(4, rice)
                word(6, pop)
                word(8, land)
                m[city+11] = control
                word(14, industry)
                run(0xA429, 0xA51A)
                run(0xA5EE, 0xA6DF)
                yield [setting, control, pop, industry, land, gold, rice,
                       int.from_bytes(m[city+2:city+4], "little"), int.from_bytes(m[city+4:city+6], "little")]


def deployment(prg):
    m, run = probe(prg, 0x0C, 0x0D)
    m[0x8000:0xA000] = block(prg, 6, 0x8000, PAGE)
    def word(address):
        return int.from_bytes(m[address:address+2], "little")
    seen = set()
    for city in range(30):
        for i, attacker in enumerate(block(prg, 0x10, 0x9D72+8*city, 8)):
            if attacker == 255:
                break
            variant = block(prg, 0x10, 0x9E62+8*city+i, 1)[0]
            if (city, variant) in seen:
                continue
            seen.add((city, variant))
            start = word(0x8000+2*city)+34*variant
            bounds = word(0x932E+2*city)+4*variant
            # Run the original automatic placement scan with the first five positions occupied.
            m[0x600:0x628] = bytes([255])*40
            m[0x60A:0x60F] = m[start+1:start+10:2]
            m[0x61E:0x623] = m[start:start+10:2]
            m[0x509] = 15
            m[0x10:0x12] = start.to_bytes(2, "little")
            run(0xC3F5, 0xC41B)
            x, y = m[0x60F], m[0x623]
            m[0x10:0x12] = bounds.to_bytes(2, "little")
            m[0], m[1] = x, y
            accepted = run(0xC46E, 0xC48B, 0xC48D) == 0xC48B
            yield [attacker, city, x, y, int(accepted), *m[bounds:bounds+4]]
    if len(seen) != 91:
        raise ValueError("Unexpected number of attacking deployments")


def rations(prg):
    # CD78 runs after BE01 starts the next day. Stop before experience or the siege report.
    for attack, defense in ((1, 249), (249, 250), (250, 499), (500, 500), (930, 3000),
                            (1200, 3000), (1750, 2500), (9999, 10000), (10000, 9999)):
        m, run = probe(prg, 0x0C, 9)
        m[0x504] = 128
        m[0x664:0x678] = bytes([255])*20
        for side, troops in enumerate((defense, attack)):
            while troops:
                slot = m[0x664:0x678].index(255, 10*side)
                m[0x664+slot] = slot
                m[0x628+slot] = side*128
                pos = 0x63C8+slot*12
                amount = min(1000, troops)
                m[pos:pos+2] = amount.to_bytes(2, "little")
                troops -= amount
        for day, a, d in ((2, 800, 777), (11, 114, 0), (30, attack//250, defense//250),
                          (30, attack//250+1, defense//250), (31, 0, 0)):
            m[0x506] = day
            m[0x522:0x526] = d.to_bytes(2, "little")+a.to_bytes(2, "little")
            dest = run(0xCD78, 0xCDEA, 0xCF06, 0xCEAB)
            result = 0 if dest == 0xCDEA else 2 if dest == 0xCF06 else 1 if m[0] else 3
            yield [day-1, attack, defense, a, d, result,
                   int.from_bytes(m[0x524:0x526], "little"), int.from_bytes(m[0x522:0x524], "little")]


def melee(prg):
    m, run = probe(prg, 0x0C, 0x0D)
    m[0x50A] = 10
    for x, y in ((13, 14), (13, 16), (0, 0), (31, 19), (4, 20)):
        m[0x60A], m[0x61E] = x, y
        for tx in range(max(0, x-1), min(32, x+2)):
            for ty in range(max(0, y-2), min(21, y+3)):
                if ty == 15:
                    continue
                # CPU reset selects Y=0, the target slot, while 050A names the attacker.
                m[0x600], m[0x614] = tx, ty
                yield [x, y, tx, ty, int(run(0xA368, 0xA37E, 0xA3CF) == 0xA37E)]


def invitations(prg):
    m, run = probe(prg, 0x1B, 0x1C)
    m[0x402], m[0x473] = 11, 2
    for owner in (2, 3):
        m[0x6000+11*32] = owner
        rejected = [0]*16
        accepted = [0]*16
        for cursor in range(256):
            m[0x50] = cursor
            end = run(0xAB69, 0xAB8A, 0xACE0)
            roll = m[0xE8BA+cursor] & 15
            (rejected if end == 0xAB8A else accepted)[roll] += 1
            if m[0x50] != (cursor+1) % 256:
                raise ValueError("Unexpected invitation random cursor")
        yield [owner, m[0x473], *rejected, *accepted]


def allocation(prg):
    m, run = probe(prg, 0x1B, 0x1C)
    m[0x402], m[0x12], m[0x6311] = 24, 0, 1
    for troops, reserve in ((0, 0), (0, 19), (0, 100), (50, 0), (50, 42), (50, 50),
                            (890, 650), (990, 10), (990, 9), (1000, 100), (800, 9900),
                            (800, 9901), (890, 9950), (890, 10000), (990, 9950)):
        for increase in (0, 1):
            m[0x63D4:0x63D6] = troops.to_bytes(2, "little")
            m[0x42C:0x42E] = reserve.to_bytes(2, "little")
            m[0x81] = 0x80 if increase else 0x40
            run(0xD805, 0xD8B4)
            yield [troops, reserve, increase, int.from_bytes(m[0x63D4:0x63D6], "little"),
                   int.from_bytes(m[0x42C:0x42E], "little")]


def tactic_targets(prg):
    # Bingzhou. Run the actual AD80 dispatcher, including DB46, the banked
    # terrain lookup and the ownership check. Stop before starting the message.
    plain, forest, water, river = (25, 10), (26, 10), (24, 12), (25, 12)
    fort, gate, mountain, foot = (21, 9), (22, 9), (18, 12), (19, 12)
    samples = {
        0: [(forest, plain), (plain, water), (plain, (24, 7)), (foot, (17, 10)), (gate, (20, 13))],
        1: [(plain, forest), (plain, water)], 2: [(plain, forest), (plain, water)],
        3: [(plain, forest), (plain, water)], 4: [(plain, water), (forest, plain)],
        5: [(plain, (29, 16)), (plain, water), (plain, (29, 17))],
        6: [(gate, fort), (plain, fort)], 7: [(water, forest, plain), (water, forest)],
        8: [(plain, water), (plain, fort)], 9: [(mountain, foot), (foot, mountain)],
        10: [(plain, water, river), (plain, water), (plain, river, (25, 11))],
        11: [(forest, forest), (plain, plain), (forest, forest), (forest, forest)],
        12: [(plain, water, river), (plain, water)],
        13: [(fort, gate), (fort, plain)], 14: [(water, forest, plain), (plain, gate, fort)],
        15: [(plain, forest), (plain, water), (plain, fort)]
    }
    for tactic, pairs in samples.items():
        for n, (source, aim, *near) in enumerate(pairs):
            for side in (0, 1):
                m, run = probe(prg, 0x0C, 0x0D, bank_switch=True)
                m[0xe2], m[0xa8:0xaa] = 0x2c, (0x300).to_bytes(2, 'little')
                m[0x300:0x304] = block(prg, 0x18, 0x9f86+4*2, 4)
                m[0x600:0x678] = bytes([255]*120)
                caster = side*10+1
                target = caster if tactic == 11 else (1-side)*10+int(tactic == 5 and n == 1)
                troops = 99 if tactic == 11 and n == 2 else 100
                available = int(tactic != 11 or n != 3)
                m[0x4d8+4*side] = 255 if available else caster
                m[0x504], m[0x543], m[0x50a] = side*128, tactic, caster
                m[0x600+caster], m[0x614+caster] = source
                m[0x664+caster], m[0x628+caster] = 2, side*128
                m[0x63e0:0x63e2] = troops.to_bytes(2, 'little')
                if tactic != 11:
                    m[0x600+target], m[0x614+target] = aim
                    m[0x628+target] = (1-side)*128
                if near:
                    extra = (1-side)*10+2
                    m[0x600+extra], m[0x614+extra], m[0x628+extra] = *near[0], (1-side)*128
                stop = run(0xAA03, 0xAA12, 0xAA1D, 0xAA29, y=target)
                yield [tactic, caster, *source, troops, available, target, *aim, *(near or [(255, 255)])[0],
                       int(stop == 0xAA1D), m[0xabc9+tactic]]


def tactic_rolls(prg):
    # AA71 pays mobility and B02B dispatches the effect. Stop at the first
    # instruction after the success branch or at the end of a failed attempt.
    for tactic in range(16):
        for power, virtue, level, opponent, grade, distance, loyalty in (
                (85, 84, 5, 70, 1, 1, 30), (60, 40, 3, 91, 4, 5, 31),
                (100, 99, 8, 1, 0, 1, 50), (92, 44, 4, 92, 4, 2, 51),
                (96, 86, 6, 2, 1, 3, 70), (100, 100, 8, 1, 0, 4, 71)):
            if distance > 1 and tactic in (6, 9, 11, 13):
                continue
            m, run = probe(prg, 0x0C, 0x0D)
            m[0x509], m[0x50a], m[0x664], m[0x66e] = 0, 10, 1, 2
            m[0x504], m[0x50f], m[0x543] = 128, 0, tactic
            m[0x614], m[0x61e] = 14, 15+distance
            m[0x63ce], m[0x63cf], m[0x63d7] = opponent, loyalty, grade << 4
            m[0x63da], m[0x63dc], m[0x63e3] = power, virtue, level << 4
            entry = int.from_bytes(m[0xb042+2*tactic:0xb044+2*tactic], 'little')
            if tactic == 11:
                m[0x509] = 10
                m[0x63e0:0x63e2] = (100).to_bytes(2, 'little')
                m[0x505] = 18
                run(0xaa71, 0xaa9e)
                if not (m[0x63e0:0x63e2] == bytes(2) and m[0x4dc] == 10 and m[0x50] == 0):
                    raise ValueError("Unexpected tactic setup")
                threshold = 100
            else:
                if not (m[entry+3] == 0xb0):
                    raise ValueError("Unexpected tactic branch")
                passed = entry+5+m[entry+4]
                threshold = 0 if run(entry, 0xb84b, 0xb7ab, 0xb75c) == 0xb75c else m[0]
                for roll in {max(0, threshold-1), threshold, 99}:
                    m[0x50] = m.index(roll, 0xe8ba, 0xe9ba)-0xe8ba
                    m[0x505] = 18
                    end = run(0xaa71, passed, 0xaa9e)
                    if (end == passed) != (roll < threshold) or (m[0x544] == 255) != (roll >= threshold):
                        raise ValueError(f"Unexpected roll: {tactic}, {threshold}, {roll}")
            yield [tactic, power, virtue, level, opponent, grade, distance, loyalty, threshold, m[0x505]]


def tactic_links(prg):
    # Each tuple starts with the chosen opponent. The last officer has changed
    # sides without changing slots. Compare actual losses/status after success.
    river = [(24, 12), (25, 12), (26, 12), (26, 11), (27, 11), (24, 13), (24, 14)]
    seam = [(22, 14), (22, 16), (21, 16), (21, 17), (21, 18), (20, 18)]
    fort = [(23, 9), (22, 9), (21, 9), (20, 9), (23, 10)]
    grove = [(21, 14), (22, 14), (21, 16), (21, 17), (21, 13), (20, 14)]
    for tactic, start, end, groups in (
            (7, 0xb2db, 0xb303, (grove,)),
            (10, 0xb3de, 0xb3fd, (river, seam)),
            (12, 0xb474, 0xb493, (river, seam)),
            (14, 0xb51a, 0xb537, (river, seam, fort))):
        for group in groups:
            for converted in (0, 1):
                m, run = probe(prg, 0x0c, 0x0d, bank_switch=True)
                m[0xe2], m[0xa8:0xaa] = 0x2c, (0x300).to_bytes(2, 'little')
                m[0x300:0x304] = block(prg, 0x18, 0x9f86+4*2, 4)
                m[0x600:0x678] = bytes([255]*120)
                m[0x650:0x664] = bytes(20)
                m[0x504], m[0x509], m[0x50a], m[0x543] = 128, 0, 10, tactic
                m[0x66e], m[0x632], m[0x63da] = 2, 128, 90
                m[0x60a], m[0x61e] = 23, 13
                m[0x51a:0x51c] = (len(group)*900).to_bytes(2, "little")
                for i, (x, y) in enumerate(group):
                    m[0x600+i], m[0x614+i], m[0x628+i], m[0x664+i] = x, y, 0, 10+i
                    base = 0x63c0+12*(10+i)
                    m[base+8:base+10] = (900).to_bytes(2, "little")
                m[0x627+len(group)] = 128*converted
                run(start, end)
                def hit(i):
                    base = 0x63c0+12*(10+i)
                    return m[0x650+i] != 0 or int.from_bytes(m[base+8:base+10], "little") < 900
                yield [tactic, converted, sum(1 << i for i in range(len(group)) if hit(i)),
                       *[n for xy in group for n in xy]]


def tactic_status(prg):
    # Resolve a status, then run only the daily status pass. CF60 checks
    # Zhuge Liang's slot before executing the high-nibble damage pass.
    for tactic, start, end in ((2, 0xb163, 0xb179), (10, 0xb411, 0xb429), (15, 0xb5b4, 0xb5d7)):
        for side in (0, 1):
            for draw in range({2: 1, 10: 2, 15: 4}[tactic]):
                for present, troops, damage in ((True, 900, 0), (True, 900, 70), (True, 50, 35), (False, 900, 20)):
                    m, run = probe(prg, 0x0c, 9)
                    slot = (1-side)*10
                    m[0x664:0x678] = bytes([255]*20)
                    m[0x504], m[0x509], m[0x12], m[0x664+slot] = 128*side, slot, slot, 1
                    if present:
                        m[0x664+10*side] = 0x6d
                        m[0x63c1+12*0x6d] = 45
                    m[0x63d4:0x63d6] = troops.to_bytes(2, 'little')
                    m[0x50] = m.index(draw, 0xe8ba, 0xe9ba)-0xe8ba
                    run(start, end)
                    initial = m[0x650+slot]
                    m[0x50] = m.index(damage, 0xe8ba, 0xe9ba)-0xe8ba
                    run(0xcdea, 0xce14, 0xce20)
                    yield [tactic, side, draw, int(present), troops, damage, initial, m[0x650+slot],
                           troops-int.from_bytes(m[0x63d4:0x63d6], 'little')]


def enemy_tactics(prg):
    # 6F8C..8E is an already chosen AI action. Exercise C083, the shared
    # effect dispatcher and C110's switch back to the actor before input.
    for tactic in range(16):
        for side in (0, 1):
            for roll in ((0,) if tactic == 11 else (0, 99)):
                m, run = probe(prg, 0x0c, 0x0d, bank_switch=True)
                m[0xe2], m[0xa8:0xaa] = 0x2c, (0x700).to_bytes(2, 'little')
                m[0x700:0x704] = block(prg, 0x18, 0x9f86+4*2, 4)
                m[0x600:0x678] = bytes([255]*120)
                m[0x650:0x664] = bytes(20)
                caster, target = 10*side, 10*(1-side)
                m[0x504], m[0x507], m[0x50f], m[0x6f02] = 128*side, 0x24, 3, 2*side
                m[0x6f8c:0x6f8f] = bytes([caster, tactic, caster if tactic == 11 else target])
                m[0x6f07+8*2], m[0x6f07+8*4] = 131, 222
                m[0x6fa1:0x6fb5] = bytes([255]*20)
                m[0x51e], m[0x51f] = 2-side, 1+side
                for i in (0, 1):
                    m[0x51a+2*i:0x51c+2*i] = (900*m[0x51e+i]).to_bytes(2, "little")
                    m[0x522+2*i:0x524+2*i] = (500).to_bytes(2, "little")
                for slot, x, y in ((caster, 25, 10), (target, 24, 12), (target+1, 25, 12)):
                    m[0x600+slot], m[0x614+slot] = x, y
                    m[0x628+slot], m[0x664+slot] = (slot//10)*128, slot+1
                    off = 0x63c0+12*(slot+1)
                    m[off:off+5] = bytes([90, 76, 87, 34, 62])
                    m[off+8:off+10] = (900).to_bytes(2, "little")
                m[0x50] = m.index(roll, 0xe8ba, 0xe9ba)-0xe8ba
                m[0x501], m[0x543], m[0x544] = 10, 255, 255
                m[0x650+m[0x6f8e]] = 2
                run(0xc083, 0xf283, 0xf293)
                run(0xc116, 0xa1de)
                if m[0x501] != 11 or m[0x543] != tactic or m[0x544] != (255 if roll else 0):
                    raise ValueError(f"Unexpected enemy result {tactic} {side} {roll}")
                def soldiers(slot):
                    pos = 0x63c8+12*(slot+1)
                    return int.from_bytes(m[pos:pos+2], 'little')
                rice = 0x522+2*(1-side)
                yield [tactic, side, roll, m[0x509], m[0x50a], m[0x6f8e], m[0x544], *m[0x42c:0x42e],
                       m[0x42f], m[0x650+m[0x6f8e]], 1800-soldiers(target)-soldiers(target+1),
                       500-int.from_bytes(m[rice:rice+2], 'little'), 900-soldiers(caster),
                       90-m[0x63c0+12*(target+1)], int(m[0x628+target] == side*128)]


def fire_arrows(prg):
    m, run = probe(prg, 0x0C, 0x0D)
    m[0x509], m[0x50A], m[0x664], m[0x66E] = 0, 10, 1, 2
    m[0x504], m[0x50F] = 128, 0
    for distance in range(1, 6):
        m[0x614], m[0x61E] = 14, 15+distance
        for power, target, level, enemy_level, rice in (
                (83, 93, 1, 7, 779), (90, 82, 5, 3, 450), (60, 30, 3, 5, 1),
                (100, 10, 8, 0, 9999), (100, 1, 15, 0, 109), (75, 75, 1, 1, 0)):
            m[0x63CE], m[0x63D7] = target, enemy_level << 4
            m[0x63DA], m[0x63E3] = power, level << 4
            run(0xB7BE, 0xB84B)
            threshold = m[0]
            losses = []
            for roll in range(5):
                m[0x50] = next(i for i in range(256) if m[0xE8BA+i] & 15 == roll)
                m[0x522:0x524] = rice.to_bytes(2, "little")
                run(0xB251, 0xB2CC)
                loss = int.from_bytes(m[0x42C:0x42E], "little")
                if int.from_bytes(m[0x522:0x524], "little") != rice-loss:
                    raise ValueError("Wrong fire arrow rice deduction")
                losses.append(loss)
            yield [distance, power, target, level, enemy_level, rice, threshold, *losses]


def recruiting(prg):
    # City 24. Execute the actual cap, decimal cursor and purchase, skipping display work.
    for gold, reserve in ((0, 0), (19, 0), (20, 0), (190, 100), (200, 0), (220, 0),
                          (536, 0), (1999, 0), (2000, 0), (9999, 0), (9999, 9900),
                          (9999, 9999), (9999, 10000)):
        m, run = probe(prg, 0x1B, 0x1C)
        m[0x402] = 24
        m[0x6302:0x6304] = gold.to_bytes(2, "little")
        m[0x630C:0x630E] = reserve.to_bytes(2, "little")
        run(0xB294, 0xB331)
        limit = int.from_bytes(m[0x490:0x492], "little")
        for i, digit in enumerate(reversed(str(limit))):
            for pad in [0x40] * int(i > 0) + [0x10] * int(digit):
                m[0x81] = pad
                run(0xB34B, 0xDA91)
        m[0x81] = 0x10  # One more increase must be rejected.
        run(0xB34B, 0xDA91)
        run(0xB37F, 0xB3F2)
        yield [gold, reserve, limit, int.from_bytes(m[0x48E:0x490], "little"),
               int.from_bytes(m[0x6302:0x6304], "little"), int.from_bytes(m[0x630C:0x630E], "little")]


def duel_offers(prg):
    # D743 announces the duel. D7CC waits for both queues then CD22 checks the human side.
    for side in (0, 1):
        for row in (0, 1):
            for ready, confirm in ((False, True), (True, False), (True, True)):
                m, run = probe(prg, 0x0E, 0x0F)
                m[0x540], m[0x541], m[0x57C] = 10, 4, side
                m[0x560], m[0x561], m[0x562+side] = 141, 41, 3
                run(0xD743, 0xD771)
                m[0x300], m[0x304], m[0x81], m[18] = 255, 255 if ready else 0, int(confirm), row
                run(0xD7B2, 0xD7C9)
                prompt = [m[0x42C], m[16], m[17], m[0x300], m[0x304], m[0x540], m[0x541]]
                run(0xD7CC, 0xD7ED, 0xD706)
                yield [side, row, int(confirm), *prompt, m[0x540], m[0x541]]


def clash_arts(prg):
    # 0E:ABC3 uses different command counts before deployment and during melee.
    for side in range(2):
        m, run = probe(prg, 0x0E, 0x0F)
        m[0x549], m[0x562+side], m[0x81] = side, 0, 0x80
        for mid in (0, 1):
            m[0x54B] = mid
            for row in range(4):
                slot = 0x550+4*side+row
                m[0x548], m[slot] = row, 0
                run(0xABC3, 0xAC6F)
                if m[slot] != 3+int(mid and row == 0):
                    raise ValueError("Unexpected officer order count")
                m[0x81] = 0x40
                run(0xABC3, 0xAC6F)
                if m[slot]:
                    raise ValueError("Order failed to wrap")
                m[0x81] = 0x80
        for effect in (0, 1, 0x10, 0x11):
            for at in range(0x574, 0x578):
                m[at], m[0x550+4*side] = effect, 4
                opened = run(0xAB12, 0xAB50, 0xAB6E) == 0xAB50
                if opened != (not (effect & (240 if side else 15))):
                    raise ValueError("Unexpected effect gate")
                m[at] = 0
        for points in (0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 15):
            m[0x572+side] = points
            run(0xACEC, 0xAD1A)
            for choice in range(m[0x54A]+1):
                m[0x572+side], m[0x12] = points, choice
                paid = run(0xADC4, 0xADE7, 0xAF11) == 0xAF11
                yield [side, points, m[0x54A], choice, m[0xADDF+choice], int(paid), m[0x572+side]]


def investments(prg):
    m, run = probe(prg, 0x1B, 0x1C)
    finance, quote = probe(prg, 0x19, 0x1A)
    for kind, offset, limit in ((0, 8, 999), (1, 14, 999), (2, 6, 9999), (3, 10, 99)):
        for value in (limit-1, limit, limit+1):
            m[0x402], m[0x12] = 0, kind
            m[0x6000+offset:0x6002+offset] = value.to_bytes(2, "little")
            run(0xABCE if kind == 3 else 0xA40D, 0xF26D)
            if m[0x401] == 0x16:
                yield [kind, value, 0, 0, 0, 0]
                continue
            for iq in (50, 51, 80, 81):
                for roll in range(4 if kind == 3 else 5):
                    if kind == 3:
                        m[0x482] = iq
                        m[0x50] = m.index(roll, 0xE8BA, 0xE9BA)-0xE8BA
                        run(0xA4D1, 0xF26D)
                        cost = m[0x472]
                    else:
                        finance[0x470], finance[0x481], finance[0x63C2] = kind, 0, iq
                        finance[0x50] = finance.index(roll, 0xE8BA, 0xE9BA)-0xE8BA
                        quote(0xA024, 0xBADE)
                        cost = finance[0x472]
                    m[0x472] = cost
                    for balance in (cost-1, cost, 256):
                        m[0x6002:0x6004] = balance.to_bytes(2, "little")
                        if (run(0xA53D, 0xA551, 0xA566) == 0xA551) != (balance >= cost):
                            raise ValueError("Investment payment boundary")
                    yield [kind, value, 1, iq, roll, cost]


def scouting(prg):
    for city in range(30):
        for owner in (7, city % 7):
            m, run = probe(prg, 0x1B, 0x1C)
            m[0x400], m[0x401], m[0x402] = 3, 14, 11
            m[0x6F3F], m[0x6F41] = origin = (m[0xDEE9+11], m[0xDF07+11])
            m[0x6F05] = orders = 1+city%7
            # Before, during, after the one charge in the original countdown.
            m[0x46C] = 0x41
            for expected in (orders, orders-1, orders-1):
                run(0xD62F, 0xD63C)
                if m[0x6F05] != expected:
                    raise ValueError("Wrong scouting fee")
            m[0x13] = 0x80
            run(0xB460, 0xF26D)
            if (m[0x400], m[0x401]) != (3, 15):
                raise ValueError("Missing scouting map")
            at = 0x6000+32*city
            m[at] = owner
            m[0x6F3F], m[0x6F41] = m[0xDEE9+city], (m[0xDF07+city]+1) & 0xF8
            run(0xB4AA, 0xF26D)
            if m[0x402] != city:
                raise ValueError(f"Scouting cursor mismatch in city {city}")
            if owner == 7:
                if (m[0x400], m[0x401]) != (3, 23):
                    raise ValueError("Empty city revealed a report")
            else:
                m[0x304] = 255
                run(0xA01F, 0xA18A)
                m[0xA000:0xC000] = block(prg, 0x19, 0xA000, PAGE)
                m[at+17:at+27] = bytes([city, 255, city+30]+[255]*7)
                run(0xB001, 0xB040)
                if list(m[0x410:0x41A]) != [city, city+30]+[255]*8:
                    raise ValueError("Wrong scouting roster")
                m[0x40D] = 255
                run(0xB044, 0xB080)
                if (m[0x400], m[0x401], m[0x472]) != (12, 2, 0):
                    raise ValueError("Missing scouting report")
                run(0xB0EA, 0xB135)
                m[0xA000:0xC000] = block(prg, 0x1B, 0xA000, PAGE)
                run(0xB507, 0xF26D)
                if (m[0x400], m[0x401]) != (3, 17):
                    raise ValueError("Missing repeat prompt")
                m[0x12] = 0
                run(0xB55F, 0xF26D)
                if m[0x401] != 15 or m[0x6F05] != orders-1:
                    raise ValueError("Repeat scouting charged again")
                m[0x12] = 1
                run(0xB55F, 0xB584)
                if (m[0x6F3F], m[0x6F41]) != origin:
                    raise ValueError("Scouting did not restore the departure city")
            yield [city, owner, orders, m[0x6F05], m[0x400], m[0x401]]


def schemes(prg):
    m, run = probe(prg, 0x1B, 0x1C)
    m[0x42C], m[0x481] = 1, 2
    target, agent = 0x63C0+12, 0x63C0+24
    cursors = [next(i for i in range(256) if m[0xE8BA+i] & 3 == roll) for roll in range(4)]
    for intellect, virtue, grade in ((1, 1, 0), (84, 87, 3), (100, 100, 9)):
        m[agent+2], m[agent+4], m[agent+11] = intellect, virtue, grade << 4
        for loyalty in (0, 1, 30, 31, 40, 41, 50, 51, 60, 61, 70, 71, 75, 76, 97, 98, 100):
            m[target+3] = loyalty
            run(0xD043, 0xD046)
            recruit = m[1]
            run(0xD06B, 0xD06E)
            passed = min(100, m[1])
            losses = []
            for cursor in cursors:
                m[0x50], m[target+3] = cursor, loyalty
                run(0xD079, 0xD0B6, 0xD0C3)
                losses.append(loyalty-m[target+3])
            yield [intellect, virtue, grade, loyalty, recruit, passed, min(losses), max(losses)]


def order_digits(prg):
    m, run = probe(prg, 0x1D, 0x1C)
    for count in range(31):
        m[0x6F05] = count
        run(0xA7B2, 0xA7F5)
        yield [count, *m[1:5], m[7]]


def alliances(prg):
    m, run = probe(prg, 0x19, 0x1C)
    # CPU ruler 1, envoy 2. CDBA counts cities through DDBF. Preserve $05
    # between the division and the cross-bank tribute routine at A027.
    m[0x42C], m[0x481], m[0x471], m[0x6F03], m[0x402] = 1, 2, 1, 2, 0
    for ours, theirs, iq, virtue, rival in [
            (2, 3, 89, 97, 52), (1, 1, 10, 30, 100), (15, 2, 91, 43, 84),
            (1, 29, 65, 35, 100), (29, 1, 100, 100, 1), (7, 5, 88, 91, 82)]:
        for city in range(30):
            m[0x6000+32*city] = 2 if city < ours else 1 if city < ours+theirs else 7
        m[0x63CE], m[0x63DA], m[0x63DC] = rival, iq, virtue
        run(0xCDBA, 0xCE2B)
        limit = m[0x42F]
        for value in sorted({0, max(limit-1, 0), limit, 99}):
            m[0x50] = m.index(value, 0xE8BA, 0xE9BA)-0xE8BA
            offered = run(0xCDBA, 0xCE33, 0xCE4A) == 0xCE4A
            price = 0
            if offered:
                run(0xA027, 0xBB72)
                price = int.from_bytes(m[0x42F:0x431], "little")
            yield [ours, theirs, iq, virtue, rival, limit, value, int(offered), price]


def prompts(prg):
    m, run = probe(prg, 0x0C, 0x0D)
    clash, acknowledge = probe(prg, 0x0E, 0x0F)
    for a, b in [(255, 4), (255, 8), (4, 255), (0, 0), (255, 255)]:
        m[0x300], m[0x304] = a, b
        incoming = run(0xBFC7, 0xDC63, 0xBFDB)
        select = run(0xA0C1, 0xA0C6, 0xA0C7)
        if not ((select == 0xA0C7) == (incoming == 0xDC63)):
            raise ValueError("Unexpected unit prompts")
        tactic = run(0xC06B, 0xDC63, 0xC07C)
        retreat = run(0xC186, 0xDC63, 0xC13A)
        clash[0x300], clash[0x304] = a, b
        fallen = acknowledge(0xA3D7, 0xCCA8, 0xA3F1)
        for entry, stop in [(0xA40A, 0xA46C), (0xA48B, 0xA4B4), (0xA4B8, 0xA4D7)]:
            if not ((acknowledge(entry, 0xCCA8, stop) == 0xCCA8) == (fallen == 0xCCA8)):
                raise ValueError("Unexpected clash prompts")
        yield [a, b, int(incoming == 0xDC63), int(tactic == 0xDC63), int(retreat == 0xDC63), int(fallen == 0xCCA8)]


def surrender(prg):
    m, run = probe(prg, 0x0E, 0x0F)
    for side in (0, 1):
        for difficulty in range(3):
            m[0x6f02] = difficulty
            m[0x560:0x564] = bytes([176, 37, 3, 0] if side == 0 else [37, 176, 0, 3])
            threshold = m[0xd1e7+difficulty]
            m[0x5ac+11*side] = threshold
            if not (run(0xD1D8, 0xD1E6, 0xD1ED, y=11*side) == 0xD1E6):
                raise ValueError("Unexpected surrender at threshold")
            m[0x5ac+11*side] -= 1
            if not (run(0xD1D8, 0xD1E6, 0xD1ED, y=11*side) == 0xD1ED):
                raise ValueError("Unexpected surrender below threshold")
            # Resume on the accepted branch, before the text renderer runs.
            run(0xD27D, 0xD2A7, 0xD2D0)
            yield [side, difficulty, threshold, m[0x42c], *m[0x514:0x518], *m[0x560:0x564]]


def placement(prg):
    m, run = probe(prg, 0x0C, 0x0D)
    for scroll, busy, portrait, a, b in [(128, 0, 0, 255, 255), (1, 0, 255, 255, 255),
                                         (0, 1, 255, 255, 255), (0, 0, 9, 255, 255),
                                         (0, 0, 255, 3, 255), (0, 0, 255, 255, 4),
                                         (0, 0, 255, 255, 255)]:
        m[0x508], m[0x7e], m[0x40d], m[0x300], m[0x304] = scroll, busy, portrait, a, b
        # Skip the UI drawing callbacks between checks and the direction handler.
        move = run(0xC38C, 0xC3CA, 0xC396) == 0xC396 and run(0xC3A4, 0xC3CA, 0xC3AB) == 0xC3AB
        confirm = move and run(0xC3AE, 0xC3CA, 0xC3B3) == 0xC3B3
        yield [scroll, busy, portrait, a, b, int(move), int(confirm)]


def first_orders(prg):
    m, run = probe(prg, 0x0E, 0x0F)
    for responding, entry, stop in [(0, 0xCEDB, 0xCEF9), (1, 0xD035, 0xD053)]:
        for count in (0, 10):
            m[0x566], m[0x567] = count, 3 if count else 0
            m[0x580], m[0x5c2] = 255, 48
            run(entry, stop)
            row = [responding, m[0x54b], m[0x54c], m[0x566], m[0x567], m[0x580], m[0x5c2]]
            run(0xB548, 0xB552)
            if not (all(v == 255 for v in m[0x580:0x5d8])):
                raise ValueError("Unexpected initial squad slots")
            yield row


def market(prg):
    m, run = probe(prg, 0x1B, 0x1C)
    def put(address, value):
        m[address:address+2] = value.to_bytes(2, "little")
    def read(address):
        return int.from_bytes(m[address:address+2], "little")
    for sell, gold, rice, rate, amount in [
            (0,239,47,72,173), (0,239,47,72,172), (0,190,280,86,164),
            (0,450,9899,97,100), (0,450,9900,97,100), (0,9999,9999,97,9000),
            (1,190,280,75,1), (1,9924,280,75,100), (1,9925,280,75,100),
            (1,9999,9999,86,9999), (0,486,167,86,383), (1,486,167,75,167)]:
        m[0x402] = 14
        base = 0x6000 + 14 * 32
        put(base+2, gold)
        put(base+4, rice)
        m[0x492], m[0x493] = rate, 5 if gold == 486 else 0
        put(0x48e, amount)
        if sell:
            run(0xC3C9, 0xC403)
        else:
            put(0, base)
            put(2, 0x492-1)
            run(0xC254, 0xC2B0)
            if not (amount <= read(0x490)):
                raise ValueError("Unexpected market limit")
            run(0xC2EC, 0xC32B)
        price = read(0x42C)
        run(0xC420 if sell else 0xC345, 0xD568)
        yield [sell, gold, rice, rate, amount, price, read(base+2), read(base+4), m[0x493]]


def cursors(prg):
    m, run = probe(prg, 0x0C, 0x0D)
    for x, y in [(0, 0), (15, 14), (16, 16), (21, 4), (31, 19)]:
        for scratch in (bytes([5, 0, 13, 0]), bytes([0x26, 0xd3, 0, 0])):
            m[:4] = scratch
            m[0x6f3f:0x6f43] = (16*x).to_bytes(2, "little") + (16*y).to_bytes(2, "little")
            m[0x600:0x628] = bytes([255]*40)
            m[0x60a], m[0x61e] = x, y
            run(0xD68A, 0xD6CB)
            if not ((m[0], m[1]) == (x, y)):
                raise ValueError("Unexpected cursor coordinates")
            yield [*scratch, *m[0x6f3f:0x6f43], m[0], m[1]]


def treaties(prg):
    # Run both sides of the reply signal, then count actual monthly ticks until expiry.
    for player in range(7):
        other = (player+1) % 7
        for action in range(4):  # accept envoy, refuse envoy, outgoing agreement, cancellation
            m, run = probe(prg, 0x19, 0x1C)
            slots = [0x6F0B+8*a+b//2 for a, b in ((player, other), (other, player))]
            for at, target in zip(slots, (other, player)):
                m[at] = 0x05 if target & 1 else 0x50
            if action < 2:
                notice, answer = probe(prg, 0x19, 0x1A)
                notice[0x40C] = action
                answer(0xCD7B, 0xCD8B)
                ai, decide = probe(prg, 0x0A, 0x0B)
                ai[0x6000:0x8000] = m[0x6000:0x8000]
                ai[0x6F8B], ai[0x6F03], ai[0x38] = notice[0x6F8B], other, player
                ai[0x6F07+8*other], ai[0x6F07+8*player] = 173, 131
                ai[0x6000], ai[0x6011], ai[0x6020], ai[0x6031] = other, 173, player, 131
                ai[0x39], ai[0x3A], ai[0x6002], ai[0x6022] = 0, 96, 200, 180
                decide(0xB78B, 0xB616)
                m[0x6000:0x8000] = ai[0x6000:0x8000]
            else:
                m[0x470], m[0x472], m[0x471], m[0x401] = player, player, other, 17
                run(0xD29B, 0xD2B3)
                if action == 3:
                    m[0x401] = 6
                    run(0xCEC7, 0xCEDF)
            initial = [m[at] for at in slots]
            m[0x6F00], m[0x6F01] = 99, 11
            for ticks in range(16):
                if not any((m[at] >> (4*(target & 1))) & 15 for at, target in zip(slots, (other, player))):
                    break
                m[0x6F04] = 6
                run(0xA046, 0xA06B)
            yield [player, other, action, *initial, ticks, m[0x6F00], m[0x6F01],
                   m[slots[0]], m[slots[1]], m[0x6002], int.from_bytes(m[0x6022:0x6024], "little")]


def gifts(prg):
    for rice in (0, 1):
        for high in (0, 1, 2):
            m, run = probe(prg, 0x0A, 0x0B)
            m[0x6f03], m[0x38], m[0x39] = 0, 2, rice
            m[0x6f07], m[0x6f17] = 173, 131
            source, target = 0x6000 + 12*32, 0x6000 + 11*32
            m[source], m[source+17], m[target], m[target+17] = 0, 173, 2, 131
            for at, balance in [(source, 1000), (target, 350)]:
                m[at+2:at+6] = balance.to_bytes(2, "little") * 2
            m[0x42f:0x432] = bytes([12, 1, high])
            run(0xB73A, 0xB746)
            run(0xB7CE, 0xB823, 0xB836)
            balances = [int.from_bytes(m[at+i:at+i+2], "little") for at in (source, target) for i in (2, 4)]
            yield [rice, 12, 1, high, m[0x3a], m[0x3b], *balances]


def succession(prg):
    # 0B:CA68 tries the faction list before CB05 compares virtues.
    # Stop before the unrelated loyalty rolls and resume at the FC notification.
    for faction in range(7):
        for ranks in ((), (82, 71), (82, 82), (71, 82), (1, 99)):
            m, run = probe(prg, 0x0A, 0x0B)
            offset = 0xcad8+2*faction
            priority = int.from_bytes(m[offset:offset+2], "little")
            first = m[priority] if ranks == (1, 99) else 5
            other = m[priority+1] if ranks == (1, 99) else 6
            m[0x40], m[0x38] = faction, 173
            lord = 0x6f07 + faction*8
            m[lord], m[lord+3] = 173, 3
            for city in range(30):
                m[0x6000+city*32] = 7
            for i, virtue in enumerate(ranks):
                at, officer = 0x6000 + (11+i)*32, (first, other)[i]
                m[at], m[at+17:at+27] = faction, bytes([officer]+[255]*9)
                m[0x63c4+officer*12] = virtue
            if run(0xCA68, 0xCB6B, 0xCA7F) == 0xCB6B:
                run(0xCB74, 0xCB79)
            signal = m[0x6f8b]
            dest = 0xC905 if ranks else 0xC91B
            m[0xc000:0xe000] = block(prg, 0x1A, 0xc000, PAGE)
            run(0xC83A, dest)
            # Skip text drawing, preserving the two parameters it consumes.
            run(dest, 0xC90D, 0xC92C)
            run(0xC910 if ranks else 0xC92F, 0xC91A, 0xC939)
            yield [faction, *(ranks or (-1, -1)), m[0x38], m[lord], signal, m[0x401], m[0x42c], m[0x27]]


def march_targets(prg):
    m, run = probe(prg, 0x1B, 0x1C)
    m[0x8000:0xA000] = block(prg, 0x10, 0x8000, PAGE)
    for faction in range(7):
        for other in range(8):
            for target, pact in ((10, 0), (10, 4), (0, 0)):
                # Keep the neighbouring nibble nonzero to detect a swapped selector.
                flags = 0x0b | pact << 4 if other & 1 else 0xb0 | pact
                m[0x470], m[0x402], m[0x6f03] = 11, target, faction
                m[0x6000+target*32] = other
                m[0x6f0b+8*faction+other//2] = flags
                stop = run(0xAF42, 0xAF7E, 0xAF9F, 0xAFA9)
                yield [faction, other, target, flags, int(stop == 0xAF7E)]


def occupation(prg):
    for army in ([42], [131, 42], list(range(35, 45))):
        for gold, rice in ((200, 300), (9989, 9899), (9990, 9900), (9999, 0)):
            m, run = probe(prg, 0x1B, 0x1C)
            city = 0x6000+10*32
            m[0x507], m[0x471], m[city] = 0x27, 10, 7
            m[0xee:0xf0] = (0x6f17).to_bytes(2, "little")
            m[0x6f17:0x6f19] = bytes([131, 11])
            m[city+17:city+27] = bytes([255]*10)
            m[0x66e:0x678] = bytes(army+[255]*(10-len(army)))
            for addr, amount in ((0x526, gold), (0x522, rice), (0x42f, 10), (0x432, 100)):
                m[addr:addr+2] = amount.to_bytes(2, "little")
            m[0x400:0x402] = bytes([3, 4])
            run(0xB5B5, 0xB670)
            run(0xB678, 0xB6ED)
            yield [len(army), gold, rice, int.from_bytes(m[city+2:city+4], "little"),
                   int.from_bytes(m[city+4:city+6], "little"), m[city], m[0x6f18],
                   *m[0x400:0x402], *m[city+17:city+27]]


def sorties(prg):
    for size in (1, 2, 4, 10):
        for mask in sorted({1, 1 << (size-1), (1 << size)-1, (1 << size)//2-1} - {0}):
            for governor in sorted({0, size-1}):
                m, run = probe(prg, 0x1B, 0x1C)
                city = 0x6000+14*32
                m[city], m[0x402], m[0x470], m[0x471] = 2, 14, 14, 12
                m[city+17:city+27] = bytes(list(range(20, 20+size))+[255]*(10-size))
                m[0x481] = 20+governor
                run(0xB70B, 0xB734)
                roster = m[city+17:city+17+size]
                sent = [v for i,v in enumerate(roster) if mask & (1 << i)]
                m[0x481:0x48b] = bytes(sent+[255]*(10-len(sent)))
                prompt = run(0xB01D, 0xB03F, 0xB08C)
                m[0x151:0x15b] = m[0x481:0x48b]
                m[0x481] = sent[-1]
                target = 0x6000+12*32
                m[target], m[target+17:target+27] = 0, bytes([35, 36]+[255]*8)
                m[0xa000:0xc000] = block(prg, 0x19, 0xa000, PAGE)
                run(0xB7D9, 0xB8D6)
                # The AI taking the same roster as defenders on its turn.
                cpu, defend = probe(prg, 0x0A, 0x0B)
                cpu[0x38], cpu[city] = 14, 2
                cpu[city+17:city+17+size] = roster
                cpu[city+17+size:city+27] = bytes([255]*(10-size))
                defend(0xA831, 0xA84E)
                yield [size, governor, mask, int(prompt==0xB03F), cpu[0x664], m[0x664], m[0x66e],
                       m[city], *m[city+17:city+27]]


def war_news(prg):
    # Exercise the AI-vs-human split and the timed announcement separately.
    # No simulation of the actual fight: both cartridge result branches are inputs.
    for attacker in range(7):
        for won in (False, True):
            defender = (attacker+1)%7
            m, run = probe(prg, 0x0A, 0x0B)
            m[0x38], m[0x3a], m[0x6000+12*32], m[0x6f03] = 12, 11, defender, attacker
            for faction in (attacker, defender):
                m[0x6f07+8*faction] = 100+faction
            m[0x6f0a+8*attacker] = 3
            run(0xA876, 0xA8CB)
            if not (m[0x6f8b] == 0xfe):
                raise ValueError("Unexpected war bulletin")
            m[0x6f0a+8*defender] = 3
            run(0xA876, 0xA8CC)
            run(0xAEB3 if won else 0xAEB9, 0xAEB8, 0xAEBE)
            run(0xA8D1, 0xA8D6)
            m[0xc000:0xe000] = block(prg, 0x1A, 0xc000, PAGE)
            run(0xC83A, 0xC8CF)
            run(0xC8F0, 0xC904)
            run(0xCACB, 0xCAD3)
            run(0xCAFD, 0xCB21)
            run(0xCB26, 0xCB2E)
            yield [attacker, defender, m[0x507], m[0x50e], m[0x6f8b], m[0x6f8c], m[0x401],
                   m[0x0b], m[0x4a0]]


def main():
    routines = {f.__name__: f for f in (dates, transitions, reports, withdrawals, casualties, injury_rolls,
                                        income, deployment, rations, melee, invitations, order_digits, schemes, scouting,
                                        recruiting, duel_offers, allocation, fire_arrows, market, prompts, alliances,
                                        first_orders, placement, surrender, cursors, gifts, succession, sorties, war_news,
                                        occupation, march_targets, tactic_targets, tactic_rolls, tactic_links, tactic_status,
                                        enemy_tactics, retreat_routes, treaties, investments, clash_arts, commander_exit)}
    parser = argparse.ArgumentParser()
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--write", action="store_true", help="replace only derived numeric test cases")
    group.add_argument("--add", nargs="+", choices=routines, help="run and append only new groups, refusing replacement")
    group.add_argument("--only", nargs="+", choices=routines, help="check selected routines without a build")
    args = parser.parse_args()
    start = perf_counter()
    prg = read_prg()
    existing = json.loads(RESULTS.read_text(encoding="ascii")) if args.add else {}
    if args.add and existing.keys() & set(args.add):
        raise ValueError("Use --only for existing groups. Reviewed samples cannot be replaced by --add.")
    cases = {name: list(routines[name](prg)) for name in (args.add or args.only or routines)}
    if args.write or args.add:
        if not all(cases.values()):
            raise ValueError("Empty ROM group")
        lines = [f'  "{name}": [\n    ' + ",\n    ".join(map(json.dumps, rows)) + "\n  ]"
                 for name, rows in (existing | cases).items()]
        RESULTS.write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="ascii")
    else:
        expected = json.loads(RESULTS.read_text(encoding="ascii"))
        if not args.only and cases.keys() != expected.keys():
            raise ValueError("ROM sample groups differ")
        for name, rows in cases.items():
            if rows != expected.get(name):
                raise ValueError(f"ROM results differ from reviewed samples: {name}")
    print("BWH_NATIVE_OK", *(f"{k}={len(v)*(256 if k in ('injury_rolls','invitations') else 1)}" for k,v in cases.items()),
          f"{perf_counter()-start:.3f}s")


if __name__ == "__main__":
    main()
