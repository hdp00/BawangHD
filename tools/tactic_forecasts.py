"""Read-only bounds check against the translated PRG, using isolated synthetic records."""
from rom_probes import probe, read_prg


def span(memory, run, entry, stop, output, cursor=0x50):
    # A hit can level up the caster. Never reuse the resulting stats on a new draw.
    original = bytes(memory)
    results = []
    for position in range(256):
        memory[:] = original
        memory[cursor] = position
        run(entry, stop)
        results.append(output(memory))
    memory[:] = original
    return tuple((min(values), max(values)) for values in zip(*results))


def report(state):
    return int.from_bytes(state[0x42c:0x42e], "little"), state[0x42f]


def main():
    prg = read_prg()
    cases = 0
    # Skip the separately tested success roll and start with its success branch.
    for entry, stop, troops, hp in (
        (0xb070, 0xb0dc, (163, 200), (0, 0)),
        (0xb0eb, 0xb154, (0, 0), (11, 15)),
        (0xb188, 0xb1d4, (109, 156), (0, 0)),
        (0xb1e3, 0xb242, (198, 253), (0, 0)),
        (0xb3c4, 0xb3cf, (109, 156), (11, 15)),
        (0xb4c6, 0xb50b, (235, 434), (0, 0)),
        (0xb55c, 0xb5a5, (279, 325), (0, 0)),
    ):
        m, run = probe(prg, 0x0c, 0x0d, bank_switch=True)
        m[0xe2], m[0x509], m[0x50a], m[0x504] = 0x2c, 0, 10, 128
        m[0x664], m[0x66e] = 1, 2
        m[0x63d9], m[0x63da], m[0x63e3] = 78, 93, 0x50
        m[0x63cc], m[0x63d4:0x63d6] = 95, (900).to_bytes(2, "little")

        assert span(m, run, entry, stop, report) == (troops, hp)
        cases += 1
        if entry == 0xb3c4:
            m[0x63cc] = 5
            assert span(m, run, entry, stop, report) == ((0, 0), (5, 5))
            cases += 1
        if entry == 0xb070:
            m[0x63da], m[0x63e3] = 100, 0xf0
            assert span(m, run, entry, stop, report) == ((34, 280), (0, 0))
            cases += 1

    # Triggered ambush, including the carry from the first addition at B9F0.
    for flags, expected in ((0x50, (311, 404)), (0x7c, (496, 589))):
        m, run = probe(prg, 8, 9)
        m[0x24], m[0x23], m[0x6f8c], m[0x664] = flags, 93, 0, 1
        m[0x63d4:0x63d6] = (900).to_bytes(2, "little")
        assert span(m, run, 0xb9e9, 0xbaad, report, 0x6f92) == (expected, (0, 0))
        cases += 1

    for slot, kind, damage in ((11, 0, (41, 46)), (12, 1, (54, 60)), (13, 2, (83, 92)), (14, 3, (83, 92))):
        m, run = probe(prg, 14, 15)
        m[0x560], m[0x63da], m[0x1c], m[0x5c2+slot] = 2, 93, slot, kind
        assert span(m, run, 0xb4e3, 0xb547, lambda state: (state[0],)) == (damage,)
        cases += 1

    for side in (0, 1):
        for ground in (0, 5):
            m, run = probe(prg, 14, 15)
            m[0x544], m[0x549], m[0x560+side], m[0x561-side] = ground, side, 2, 1
            m[0x63e3], m[0x63d7], m[0x63ce] = 0x50, 0x20, 87
            blocked = run(0xaf26, 0xafc9, 0xafb4) == 0xafc9
            assert (0 if blocked else m[0x0a]) == (0 if ground == 5 and not side else 30)
    print(f"BWH_FORECAST_OK {cases} x 256 draws + 4 challenge cases")


if __name__ == "__main__":
    main()
