"""Read-only analysis of the local translated cartridge. No emulator required."""
import argparse
import hashlib
from pathlib import Path

ROM = Path(__file__).resolve().parents[1] / "local" / "game.nes"
FINGERPRINT = "0586B01EE3835C92A398F5DFEEA1318E022F588A7788D6ADBB053E09EC597786"
PAGE = 8192
# Official NMOS 6502 instructions. Unrecognized opcodes stop the listing.
OPS = """BRK ORA - - - ORA ASL - PHP ORA ASL - - ORA ASL -
BPL ORA - - - ORA ASL - CLC ORA - - - ORA ASL -
JSR AND - - BIT AND ROL - PLP AND ROL - BIT AND ROL -
BMI AND - - - AND ROL - SEC AND - - - AND ROL -
RTI EOR - - - EOR LSR - PHA EOR LSR - JMP EOR LSR -
BVC EOR - - - EOR LSR - CLI EOR - - - EOR LSR -
RTS ADC - - - ADC ROR - PLA ADC ROR - JMP ADC ROR -
BVS ADC - - - ADC ROR - SEI ADC - - - ADC ROR -
- STA - - STY STA STX - DEY - TXA - STY STA STX -
BCC STA - - STY STA STX - TYA STA TXS - - STA - -
LDY LDA LDX - LDY LDA LDX - TAY LDA TAX - LDY LDA LDX -
BCS LDA - - LDY LDA LDX - CLV LDA TSX - LDY LDA LDX -
CPY CMP - - CPY CMP DEC - INY CMP DEX - CPY CMP DEC -
BNE CMP - - - CMP DEC - CLD CMP - - - CMP DEC -
CPX SBC - - CPX SBC INC - INX SBC NOP - CPX SBC INC -
BEQ SBC - - - SBC INC - SED SBC - - - SBC INC -""".split()


def read_prg():
    data = ROM.read_bytes()
    if hashlib.sha256(data).hexdigest().upper() != FINGERPRINT:
        raise ValueError("Unexpected cartridge version")
    return data[16:16 + data[4] * 16384]


def block(prg, bank, pc, size):
    if not 0 <= bank < 32 or not 0x8000 <= pc <= 0xFFFF:
        raise ValueError("Expected an 8 KiB PRG bank (00..1F) and a CPU address (8000..FFFF)")
    offset = pc % PAGE
    if not 0 < size <= PAGE - offset:
        raise ValueError("Confirm the next bank before crossing a page boundary")
    start = bank * PAGE + offset
    return prg[start:start + size]


def decode(prg, bank, pc):
    op = block(prg, bank, pc, 1)[0]
    name = OPS[op]
    if name == "-":
        raise ValueError(f"Unknown opcode or data at {bank:02X}:{pc:04X}")
    if op in (0x20, 0x6C) or op % 16 >= 12 or op % 32 == 25:
        word = int.from_bytes(block(prg, bank, pc, 3)[1:], "little")
        suffix = "" if not op & 16 else ",Y" if op % 32 == 25 or op == 0xBE else ",X"
        operand = f"(${word:04X})" if op == 0x6C else f"${word:04X}{suffix}"
        return 3, name, operand
    if op in (0xA0, 0xA2, 0xC0, 0xE0) or op % 32 == 9:
        return 2, name, f"#${block(prg, bank, pc, 2)[1]:02X}"
    if op % 32 == 16:
        distance = int.from_bytes(block(prg, bank, pc, 2)[1:], "little", signed=True)
        return 2, name, f"${(pc + 2 + distance) & 0xFFFF:04X}"
    if op % 32 in (1, 17):
        addr = block(prg, bank, pc, 2)[1]
        return 2, name, f"(${addr:02X},X)" if op % 32 == 1 else f"(${addr:02X}),Y"
    if 4 <= op % 16 <= 6:
        suffix = "" if not op & 16 else ",Y" if op in (0x96, 0xB6) else ",X"
        return 2, name, f"${block(prg, bank, pc, 2)[1]:02X}{suffix}"
    return 1, name, "A" if op in (0x0A, 0x2A, 0x4A, 0x6A) else ""


def listing(prg, bank, pc, end):
    if end < pc or pc // PAGE != end // PAGE:
        raise ValueError("Specify an ascending address range within one CPU page")
    while pc <= end:
        size, mnemonic, operand = decode(prg, bank, pc)
        print(f"{bank:02X}:{pc:04X}  {mnemonic} {operand}")
        pc += size


def price(prg, city):
    sell, buy = block(prg, 0x10, 0x8FC0 + city * 2, 2)
    return buy, sell


def candidates(prg, city):
    row = block(prg, 0x11, 0x8B1C + city * 20, 20)
    for officer, year in zip(row[::2], row[1::2]):
        if officer == 255:
            break
        yield officer, year


def turns(prg):
    # 19:A06B indexes the row selected at initialization, then the slot in the month.
    for row in range(5):
        factions = block(prg, 0x19, 0xA104 + row * 8, 7)
        if sorted(factions) != list(range(7)):
            raise ValueError(f"Invalid turn order in row {row}")
        print(f"row {row} factions:", *factions)
    orders = block(prg, 0x19, 0xA0E4, 31)
    print("orders by city count (0..30):", *orders)


def officer_name(prg, officer, show=False):
    """17:B1FA passes the officer ID to 18:CFA3. Inspect local glyphs only."""
    if not 0 <= officer < 237:
        raise ValueError("Expected officer ID 0..236")
    record = block(prg, 0x11, 0x8DB4 + 13 * officer, 13)
    page = record[0]
    chars = [record[k:k + 4] for k in (1, 5, 9)]
    for i, char in enumerate(chars):
        if i == 2 and char == bytes([255] * 4):
            continue
        first = char[0]
        if first > 46 or first % 16 == 15 or list(char) != [first, first + 1, first + 16, first + 17]:
            raise ValueError(f"Unexpected glyph layout for officer {officer}")
    if show:
        data = ROM.read_bytes()
        start = 16 + len(prg) + 1024 * page
        if start + 1024 > len(data):
            raise ValueError("Name page outside CHR")
        print(f"officer {officer} CHR {page:02X}")
        for row in range(16):
            line = []
            for char in chars:
                if char[0] == 255:
                    continue
                for tile in char[row // 8 * 2:row // 8 * 2 + 2]:
                    bits = data[start + tile * 16 + row % 8]
                    line.append("".join("#" if bits & (128 >> x) else " " for x in range(8)))
            print("".join(line))
    return page, *(char[0] for char in chars)


def audit_campaign(prg):
    # Verify the branch and its write together. These checks need no emulated frames.
    if (block(prg,0x19,0xB647,6)!=bytes.fromhex("62 63 64 65 60 61") or
        block(prg,0x19,0xB713,6)!=bytes.fromhex("72 73 74 75 70 71")):
        raise ValueError("Unexpected troop type glyph table")
    anchors = {
        0x0B: [(0xDBB1,"STA","$0544")],
        0x0C: [(0xB243,"JSR","$B7BE"),(0xB814,"LDX","#$0A"),(0xB816,"LDA","$050F"),
               (0xB819,"CMP","#$03"),(0xB81B,"BNE","$B82C"),(0xB81D,"LDA","$6F02"),
               (0xB820,"CMP","#$01"),(0xB822,"BEQ","$B82C"),(0xB824,"LDX","#$14"),
               (0xB826,"CMP","#$02"),(0xB828,"BEQ","$B82C"),(0xB82A,"LDX","#$05"),
               (0xB82C,"STX","$14"),(0xB837,"ADC","$14"),(0xB849,"STA","$00")],
        0x09: [(0xD754,"LDA","$0544"),(0xD757,"STA","$6F02")],
        0x0A: [(0xA054,"LDA","$6F02"),(0xA05A,"ORA","$6F03"),(0xA05E,"LDA","$A133,Y"),
               (0xA876,"LDA","$6F03"),(0xA879,"ASL","A"),(0xA87A,"ASL","A"),
               (0xA87B,"ASL","A"),(0xA87C,"ASL","A"),(0xA87D,"STA","$22"),
               (0xA883,"AND","#$07"),(0xA885,"ORA","$22"),(0xA887,"STA","$0507"),
               (0xA88D,"STA","$050E")],
        0x19: [(0xA046,"INC","$6F04"),(0xA04C,"CMP","#$07"),(0xA04E,"BCC","$A06B"),
               (0xA058,"LDY","$6F01"),(0xA05B,"INY",""),(0xA05C,"CPY","#$0C"),
               (0xA05E,"BCC","$A065"),(0xA060,"LDY","#$00"),(0xA062,"INC","$6F00"),
               (0xA065,"STY","$6F01"),(0xA068,"JSR","$A209"),(0xA078,"STA","$6F03"),
               (0xA06B,"LDA","$6F45"),(0xA06E,"ASL","A"),(0xA06F,"ASL","A"),(0xA070,"ASL","A"),
               (0xA071,"ORA","$6F04"),(0xA075,"LDA","$A104,Y"),(0xA0AA,"JSR","$A19F"),
               (0xA0AD,"LDY","$0003"),(0xA0B0,"LDA","$A0E4,Y"),(0xA1A4,"STA","$0003"),
               (0xA1A7,"LDA","#$1D"),(0xA1AA,"JSR","$F2AF"),(0xA1B1,"AND","#$0F"),
               (0xA1B3,"CMP","$0002"),(0xA1B6,"BNE","$A1BB"),(0xA1B8,"INC","$0003"),
               (0xA1BD,"SBC","#$01"),(0xA1BF,"BPL","$A1A9"),
               (0xA08F,"BEQ","$A041"),(0xA0B3,"STA","$6F05"),(0xA45D,"LDY","$6F02"),
               (0xA460,"LDA","$A527,Y"),(0xB5A6,"LDY","#$0B"),(0xB5F6,"LDY","#$03"),
               (0xB016,"LDA","#$06"),(0xB018,"STA","$00BB"),
               (0xB630,"LDY","#$0B"),(0xB632,"LDA","($10),Y"),(0xB634,"LSR","A"),
               (0xB635,"LSR","A"),(0xB636,"AND","#$03"),(0xB638,"ASL","A"),
               (0xB63A,"LDA","$B647,Y"),(0xB640,"LDA","$B648,Y"),
               (0xB64D,"LDY","#$0B"),(0xB64F,"LDA","($10),Y"),(0xB651,"LSR","A"),
               (0xB652,"LSR","A"),(0xB653,"AND","#$03"),(0xB655,"ASL","A"),
               (0xB657,"LDA","$B713,Y"),(0xB65D,"LDA","$B714,Y"),
               (0xB6C5,"LDY","#$06"),(0xB6D8,"ASL","$0001")],
        0x1A: [(0xC55F,"LDA","$6F00"),(0xC563,"ADC","#$64"),(0xC578,"ADC","#$01")],
        0x1B: [(0xA0A6,"CMP","#$1E"),(0xA0AA,"LDA","#$0F"),(0xA0AC,"STA","$0400"),
               (0xA0B3,"LDA","$6F05"),(0xA0B6,"BMI","$A0BA"),(0xA0B8,"BNE","$A0C7"),
               (0xA0BA,"LDA","#$0B"),(0xA0BC,"STA","$0400"),(0xA0BF,"LDA","#$00"),
               (0xA0C1,"STA","$0401"),(0xA0C4,"JMP","$F28B"),(0xA0DF,"JSR","$DDF2"),
               (0xAEC8,"CMP","$0402"),(0xAECB,"BNE","$AED7"),(0xB711,"LDY","#$11"),
               (0xB71C,"CMP","$0481"),(0xB728,"STA","($00),Y"),(0xB72F,"STA","($00),Y"),
               (0xB45D,"JSR","$D5BD"),(0xB4AA,"JSR","$DEBA"),(0xB4E0,"CMP","#$07"),
               (0xB4E2,"BNE","$B4EE"),(0xB562,"BNE","$B56E"),(0xB564,"LDA","#$0F")],
        0x0D: [(0xCBA7,"SBC","$0A"),(0xCBB4,"BCS","$CBBE"),(0xCBC8,"STA","$051E"),
               (0xCC04,"SBC","$0A"),(0xCC11,"BCS","$CC1B"),(0xCC25,"STA","$051F"),
               (0xCD2D,"JSR","$D0E1"),(0xD0ED,"STA","$050A"),(0xD261,"CMP","$052B"),
               (0xD264,"BNE","$D26C"),(0xD269,"STX","$052C")],
    }
    for bank, entries in anchors.items():
        for pc, mnemonic, operand in entries:
            if decode(prg, bank, pc)[1:] != (mnemonic, operand):
                raise ValueError(f"Unexpected campaign logic at {bank:02X}:{pc:04X}")
    print(f"BWH_CAMPAIGN_CODE_OK instructions={sum(map(len, anchors.values()))}")


def audit_endings(prg):
    # Read the inline addresses after EE07 as data, not instructions.
    def word(bank, pc):
        return int.from_bytes(block(prg, bank, pc, 2), "little")
    if (word(0x1B, 0xA025 + 15 * 2), word(0x1B, 0xA07A), word(0x19, 0xA01F)) != (0xA075, 0xA01E, 0xC435):
        raise ValueError("Unrecognized unification entry")
    if [word(0x1A, 0xC43B + 2 * i) for i in range(3)] != [0xC441, 0xC5B9, 0xC5DF]:
        raise ValueError("Unrecognized report dispatch")
    anchors = {
        0x1B: [(0xA0A0,"JSR","$DDBF"),(0xA075,"LDY","#$39"),(0xA077,"JSR","$EE07")],
        0x1C: [(0xDDCC,"AND","#$07"),(0xDDCE,"CMP","$0010"),(0xDDD3,"INC","$0011"),(0xDDD7,"CPX","#$1E")],
        0x1A: [(0xC435,"LDA","$0401"),(0xC445,"STA","$042C"),(0xC469,"LDY","#$0B"),
               (0xC486,"CMP","$042C"),(0xC48E,"LDY","#$03"),(0xC4AC,"CPX","#$1E"),
               (0xC4F7,"LDA","#$82"),(0xC52F,"LDA","#$03"),(0xC53F,"STA","$0435"),
               (0xC554,"STA","$044C"),(0xC58B,"STA","$044F"),(0xC5C5,"STA","$042D"),
               (0xC60D,"LDA","$0435"),(0xC610,"CMP","#$46"),(0xC615,"CMP","#$28"),
               (0xC61A,"STX","$0541"),(0xC662,"LDY","#$02"),(0xC669,"BCC","$C674")],
        0x09: [(0xCD80,"CMP","#$1F"),(0xCD95,"SBC","$001A"),(0xCDC4,"SBC","$001C"),
               (0xCEF3,"LDA","#$BE"),(0xCEFB,"LDA","#$BF"),(0xCF02,"STA","$0514"),
               (0xCF38,"LDA","#$B5"),(0xCF5C,"STA","$0514"),(0xD694,"LDA","#$50"),
               (0xCED8,"LDA","#$0A"),(0xCEDA,"STA","$0509"),(0xCF22,"LDA","#$0A"),
               (0xCF24,"STA","$0509"),(0xD696,"STA","$050A"),(0xD6AD,"STA","$0509")],
        0x0C: [(0xA061,"LDA","$050F"),(0xA064,"CMP","#$03"),(0xA06F,"LDA","#$08"),
               (0xA07F,"LDA","$0505"),(0xA082,"BEQ","$A086"),(0xA086,"JMP","$BDC0"),
               (0xA174,"CPY","#$01"),(0xA178,"LDA","$0505"),(0xA17B,"CMP","#$02"),
               (0xA17D,"BCC","$A192"),(0xA31B,"DEC","$0505"),(0xA31E,"DEC","$0505"),
               (0xA20E,"STA","$0501"),(0xA211,"STA","$0500"),
               (0xBDF5,"STA","$050F"),(0xBE3F,"STA","$050F"),(0xBE5D,"CMP","#$03"),
               (0xBCF2,"JMP","$BDC0"),(0xBD0A,"INC","$0501"),(0xBD1D,"AND","#$03"),
               (0xBD3D,"INC","$0501"),(0xBD63,"INC","$0501"),(0xBD79,"AND","#$03"),
               (0xBF8F,"STA","$0500"),(0xBFB0,"INC","$0501"),(0xBFD1,"AND","#$01"),
               (0xA4B5,"LDY","$0509"),(0xA4C5,"BPL","$A4D6"),(0xBDDE,"EOR","#$80"),
               (0xBDE0,"STA","$0504"),(0xBE01,"INC","$0506"),(0xBE11,"LDA","$050A"),
               (0xBBA0,"LDY","$0504"),(0xBBB2,"LDA","$050E"),(0xBBBB,"LDA","$9D72,Y"),
               (0xBBCD,"CMP","#$07"),(0xBBD1,"CMP","$02")],
        0x0D: [(0xC6B9,"JMP","$A20C"),(0xC040,"INC","$0501"),(0xC146,"JMP","$BDC0"),(0xC170,"INC","$0501"),
               (0xC190,"AND","#$03"),(0xCD72,"AND","#$10"),(0xCD7A,"JSR","$BB84"),(0xCD86,"LDA","#$1E"),
               (0xD0FF,"BNE","$D134"),(0xD138,"LDA","$0628,Y"),(0xD13D,"BEQ","$D14A"),
               (0xD13F,"LDA","$0664,Y"),(0xD151,"LDA","$6F5B,Y"),(0xD210,"CMP","#$1E"),
               (0xD26C,"STA","($00),Y")],
    }
    for bank, entries in anchors.items():
        for pc, mnemonic, operand in entries:
            if decode(prg, bank, pc)[1:] != (mnemonic, operand):
                raise ValueError(f"Unexpected report logic at {bank:02X}:{pc:04X}")
    print(f"BWH_ENDINGS_OK instructions={sum(map(len, anchors.values()))} ending_thresholds=40,70")


def audit_alliance(prg):
    anchors = {
        0x1B: [(0xAF5B,"JSR","$F368"),(0xAF63,"ADC","#$04"),(0xAF73,"BNE","$AF9F"),
               (0xAF7A,"AND","#$0F"),(0xAF7C,"BNE","$AF9F")],
        0x1C: [(0xCCFB,"LDA","$0490,Y"),(0xCD0A,"JSR","$D4ED"),(0xCD0D,"BNE","$CD21"),
               (0xCD89,"JSR","$D5BD"),(0xCDC0,"JSR","$DDBF"),(0xCDCF,"JSR","$DDBF"),
               (0xCDE6,"LDY","#$02"),(0xCDFA,"LDY","#$04"),(0xCE15,"LDA","#$04"),
               (0xCE2B,"JSR","$E843"),(0xCE31,"BCC","$CE4A"),(0xCE40,"LDA","#$43"),
               (0xCE5C,"LDA","#$EC"),(0xCEAD,"JSR","$D5BD"),(0xCED0,"JSR","$D508"),
               (0xCEDC,"JSR","$D508"),(0xD288,"BEQ","$D28F"),(0xD299,"BEQ","$D2C7"),
               (0xD2A4,"JSR","$D508"),(0xD2B0,"JSR","$D508"),(0xD4F2,"ADC","#$04"),
               (0xD4FE,"AND","#$0F"),(0xD515,"BEQ","$D52D"),(0xD517,"LDX","#$0C"),
               (0xD520,"LDX","#$C0"),(0xD52A,"STA","($00),Y"),(0xD540,"STA","($00),Y")],
        0x19: [(0xA027,"JMP","$BB03"),(0xA030,"JMP","$BB73"),(0xBB3C,"JSR","$E862"),
               (0xBB45,"STY","$042D"),(0xBB4B,"SBC","$042F"),(0xBB5E,"JSR","$EBE9"),
               (0xBB7E,"CMP","#$F0"),(0xBB87,"SBC","$042F"),(0xBB9D,"STA","$042D"),
               (0xBBC0,"ADC","$042F"),(0xA21F,"SBC","#$01"),(0xA22C,"SBC","#$10")],
    }
    for bank, entries in anchors.items():
        for pc, mnemonic, operand in entries:
            if decode(prg, bank, pc)[1:] != (mnemonic, operand):
                raise ValueError(f"Unexpected alliance logic at {bank:02X}:{pc:04X}")
    print(f"BWH_ALLIANCE_OK instructions={sum(map(len, anchors.values()))} months=12")


def audit_schemes(prg):
    anchors = {
        0x1C: [(0xCB6B,"STA","$0472"),(0xCB83,"STA","$0472"),(0xCF00,"CPX","#$0A"),
               (0xCF2C,"JSR","$DEBA"),(0xCF43,"CMP","#$07"),(0xCF47,"CMP","$6F03"),
               (0xD72D,"LDA","$0151,Y"),(0xD736,"JSR","$DD4F"),(0xD739,"CMP","$0481"),
               (0xD746,"LDA","#$81"),(0xCFA5,"BEQ","$CFC5"),(0xCFAA,"STA","$042C"),
               (0xD01F,"JSR","$D5BD"),(0xD036,"LDA","$0472"),(0xD043,"JSR","$D2E3"),
               (0xD046,"JSR","$E843"),(0xD04C,"BCC","$D051"),(0xD051,"JSR","$D41B"),
               (0xD2EF,"CMP","#$1F"),(0xD2F5,"CMP","#$29"),(0xD2FB,"CMP","#$33"),
               (0xD301,"CMP","#$3D"),(0xD307,"CMP","#$47"),(0xD30D,"CMP","#$4C"),
               (0xD354,"JSR","$EBE9"),(0xD3A9,"JSR","$EA7C"),(0xD42D,"STA","($00),Y"),
               (0xD447,"STA","($00),Y"),(0xD46C,"JSR","$EE07"),(0xD17F,"LDA","#$07"),
               (0xD181,"STA","($00),Y"),(0xD06B,"JSR","$D3C5"),(0xD06E,"JSR","$E843"),
               (0xD074,"BCC","$D079"),(0xD3D2,"LDA","#$62"),(0xD418,"JMP","$EA7C"),
               (0xD086,"LDA","#$14"),(0xD096,"JSR","$E850"),(0xD0AD,"SBC","$0010"),
               (0xD0B4,"STA","($00),Y")],
        0x0A: [(0xA006,"JMP","$CF3F")],
        0x0B: [(0xCF58,"ADC","#$46"),(0xCF66,"SBC","$20"),(0xCF76,"STA","($22),Y")],
        0x1F: [(0xE846,"CMP","#$64"),(0xE848,"BCS","$E843")],
    }
    for bank, entries in anchors.items():
        for pc, mnemonic, operand in entries:
            if decode(prg, bank, pc)[1:] != (mnemonic, operand):
                raise ValueError(f"Unexpected scheme logic at {bank:02X}:{pc:04X}: {decode(prg,bank,pc)}")
    table = tuple(int.from_bytes(block(prg,0x1C,pc,2),"little") for pc in range(0xD3AD,0xD3C5,2))
    if table != (5000,250,4000,450,3000,900,2000,1300,1000,2000,0,2400):
        raise ValueError("Unexpected recruitment thresholds")
    print(f"BWH_SCHEME_OK instructions={sum(map(len, anchors.values()))} bands=6")


def audit_missions(prg):
    # F8 waits for choice 0/1. FA is posted only after the officer has moved.
    anchors = {
        0x0A: [(0xB626,"JSR","$B837"),(0xB630,"STA","$0042"),(0xB652,"CMP","#$03"),
               (0xB6BB,"ADC","#$02"),(0xB70E,"CMP","#$32"),(0xB73D,"STA","$003A"),
               (0xB740,"LDA","$0431"),(0xB743,"STA","$003B"),(0xB746,"JSR","$B7A2"),
               (0xB76F,"STA","$0040"),(0xB77C,"STA","$0041"),(0xB783,"STA","$6F44"),
               (0xB786,"LDA","#$F8"),(0xB788,"STA","$6F8B"),(0xB794,"BEQ","$B799"),
               (0xB799,"JSR","$B90A"),(0xB79C,"JSR","$B7CE"),(0xB7E1,"SBC","$003A"),
               (0xB806,"JSR","$B955"),(0xB816,"ADC","$003A"),(0xB829,"ADC","$003A"),
               (0xB913,"JSR","$B923"),(0xB91F,"JSR","$B923"),(0xB947,"ORA","#$0A"),
               (0xB950,"ORA","#$A0"),(0xB977,"LDA","$2B"),(0xBA9F,"STA","($20),Y"),
               (0xBAB2,"JSR","$CF3F"),(0xBABB,"STA","$0042"),(0xBACA,"STA","($20),Y"),
               (0xBACF,"JSR","$D3DD"),(0xBADE,"LDA","#$07"),(0xBAE5,"STA","$0043"),
               (0xBB3B,"LDA","#$FA"),(0xBB3D,"STA","$6F8B")],
        0x1A: [(0xC85A,"JMP","$C942"),(0xC868,"JMP","$C9AB"),(0xC960,"LDA","#$0E"),
               (0xC979,"STA","$6F44"),(0xC9BA,"STA","$042E"),(0xC9C2,"LDA","#$10"),
               (0xCBF5,"LDA","$0043"),(0xCC01,"LDA","#$E0"),(0xCC22,"JSR","$CD6F"),
               (0xCCB5,"LDY","$0039"),(0xCCBF,"INC","$0402"),(0xCCF7,"JSR","$ED1E"),
               (0xCD32,"LDA","$0012"),(0xCD35,"STA","$040C"),(0xCD6B,"JSR","$CD6F"),
               (0xCD7E,"STA","$6F8B")],
    }
    for bank, entries in anchors.items():
        for pc, mnemonic, operand in entries:
            if decode(prg, bank, pc)[1:] != (mnemonic, operand):
                raise ValueError(f"Unexpected mission logic at {bank:02X}:{pc:04X}")
    if block(prg,0x1A,0xCD46,4) != bytes([0,1,255,255]):
        raise ValueError("Unexpected mission options")
    print(f"BWH_MISSION_OK instructions={sum(map(len, anchors.values()))} months=10")


def audit_tactics(prg):
    if block(prg,14,0xA3C2,14)!=bytes.fromhex("d0 a3 d4 a3 f2 a3 07 a4 88 a4 b5 a4 f2 a3"):
        raise ValueError("Unexpected withdrawal dispatch")
    for pc,op,value in ((0xA420,"CMP","#$20"),(0xA438,"ADC","#$05"),(0xA469,"STA","$05AC"),
                        (0xA484,"STA","$05B7"),(0xA49C,"JSR","$A4D8"),(0xA49F,"BEQ","$A4AC"),
                        (0xA4AC,"INC","$0541"),(0xA4AF,"LDA","#$D3"),(0xA4C9,"JSR","$A4E6"),
                        (0xA4ED,"STA","$0517"),(0xA4F3,"STA","$0515")):
        if decode(prg,14,pc)[1:]!=(op,value):
            raise ValueError(f"Unexpected withdrawal logic at 0E:{pc:04X}")
    for pc,op,value in ((0xC7BB,"JSR","$F2D7"),(0xC7BE,"LDY","#$0B"),
                        (0xC7C2,"ORA","#$03"),(0xC7C4,"STA","($00),Y")):
        if decode(prg,13,pc)[1:]!=(op,value):
            raise ValueError(f"Unexpected fallen record at 0D:{pc:04X}")
    print("BWH_WITHDRAWAL_OK instructions=15")
    def words(bank,pc,count):
        return tuple(int.from_bytes(block(prg,bank,pc+2*i,2),"little") for i in range(count))

    for pc,size in zip(words(9,0xD509,9),(2,4,6,8,10,12,14,15,16)):
        if block(prg,9,pc,size+1) != bytes(range(size))+b"\xff":
            raise ValueError(f"Unexpected tactic roster at 09:{pc:04X}")
    targets = (0xADCC,0xADD8,0xADD8,0xADD8,0xADE4,0xADEE,0xADFB,0xAE68,
               0xAEC4,0xAECE,0xAF0A,0xAF73,0xAF0A,0xAFA1,0xAFD3,0xB01D)
    effects = (0xB062,0xB0DD,0xB155,0xB17A,0xB1D5,0xB243,0xB062,0xB2CD,
               0xB31C,0xB3B6,0xB3D0,0xB42A,0xB466,0xB4B8,0xB50C,0xB5A6)
    if (words(12,0xBCA3,8)!=(0xBCB3,0xBCC1,0xBCF6,0xBD13,0xBD2C,0xBD41,0xBD6F,0xBCED)
            or block(prg,9,0xCE19,7)!=bytes.fromhex("a0 2e 20 07 ee 06 a0")):
        raise ValueError("Unexpected day transition or daily experience dispatch")
    if words(12,0xADAC,16)!=targets or words(12,0xB042,16)!=effects:
        raise ValueError("Unexpected tactic dispatch")
    if words(12,0xBE84+22,6)!=(0xC110,0xC13B,0xC149,0xC178,0xC1D1,0xC1EB):
        raise ValueError("Unexpected enemy action dispatch")
    if tuple(block(prg,12,0xABC9,16))!=(6,5,4,6,7,8,8,8,10,9,9,10,10,8,12,10):
        raise ValueError("Unexpected tactic costs")
    for i,pc in enumerate(words(12,0xAC91,16)):
        size=7 if i in (6,11,15) else 4
        if block(prg,12,pc,1)[0]!=size or block(prg,12,pc+1+size,1)[0]!=size:
            raise ValueError("Unexpected tactic name width")
    anchors = {
        8: [(0xA9B0,"STA","$6F8D"),(0xAB4F,"STA","$6F8E"),(0xAC7B,"STX","$002C"),
            (0xB935,"STA","$6F8F"),(0xB944,"LDA","$04D8,Y"),(0xB95A,"LDX","$6F8C"),
            (0xB97F,"JSR","$A8E8"),(0xB985,"LDA","$6FC9,X"),(0xB99C,"JSR","$B6E5"),
            (0xBA61,"SBC","$0022"),(0xBA70,"BCS","$BA86"),(0xBA8B,"STA","($20),Y"),
            (0xBA95,"STA","($20),Y"),(0xBA9A,"STA","$042C"),(0xBAA0,"STA","$042D"),
            (0xBAAA,"STA","$6F8F"),(0xBAAF,"STA","$6F8B")],
        9: [(0xCDF4,"JSR","$CE40"),(0xCDF7,"JSR","$CF60"),(0xCDFA,"LDA","$052E"),
            (0xCDFF,"LDA","#$F0"),(0xCE11,"JSR","$CE40"),(0xCE14,"LDA","#$6D"),
            (0xCE42,"LDA","$0650,Y"),(0xCE6B,"CMP","#$47"),(0xCE79,"SEC",""),
            (0xCE8C,"STA","($00),Y"),(0xCE92,"STA","($00),Y"),(0xCE98,"ADC","$000B"),
            (0xCE9B,"STA","$000B"),(0xCEA3,"STA","$000C"),(0xCF62,"LDA","$0664,Y"),
            (0xCF65,"CMP","#$6D"),(0xCF6A,"CPY","#$14"),(0xCF6F,"STY","$052F"),
            (0xCF7B,"AND","#$03"),(0xCF7D,"CMP","#$03"),(0xCF87,"STA","$052C"),
            (0xCF8E,"STA","$052E"),(0xD4B8,"CMP","#$05"),(0xD4BD,"CMP","#$04"),
            (0xD4C2,"CMP","#$03"),(0xD4AA,"CMP","#$6D"),(0xD4B3,"CMP","#$06"),(0xD4D2,"CMP","#$28"),
            (0xD4D7,"CMP","#$3C"),(0xD4DC,"CMP","#$4B"),(0xD4E1,"CMP","#$55"),
            (0xCE22,"LDA","$04DB,Y"),(0xCE50,"STA","$0650,Y"),(0xCE70,"ADC","#$50"),
            (0xD6E1,"STA","$0664,Y")],
        12: [(0xBD41,"LDA","$052E"),(0xBD49,"LDY","$052F"),(0xBD4C,"LDA","$6FA1,Y"),
             (0xBD4F,"CMP","#$FF"),(0xBD56,"LDA","#$6D"),(0xBD58,"STA","$042C"),
             (0xBD5B,"JSR","$DEE9"),(0xBD5E,"BCS","$BD63"),(0xBD7D,"LDA","$042D"),
             (0xBD86,"STA","$042D"),(0xBD89,"LDA","#$4B"),(0xBDBD,"JMP","$A20C"),
             (0xA167,"LDA","$0650,X"),(0xA95E,"CMP","$ABC9,Y"),(0xA9C7,"CMP","#$0B"),
             (0xA52E,"STA","$6F8C"),(0xA535,"LDA","$6F8B"),(0xA53D,"LDA","$6F8F"),
             (0xA545,"INC","$0501"),(0xA55B,"LDA","$04D8,Y"),(0xA56D,"STA","$052C"),
             (0xA574,"STA","$052E"),(0xA579,"JSR","$EE07"),(0xA58A,"LDA","$6FA1,Y"),
             (0xA59D,"STA","$0509"),(0xA5B1,"STA","$052E"),(0xA5C7,"STA","$0509"),
             (0xA5CA,"STX","$050A"),(0xA5F5,"STA","$04D8,Y"),(0xA606,"JSR","$DEE9"),
             (0xA60B,"INC","$0501"),(0xA625,"LDA","$042D"),(0xA645,"LDA","#$4B"),
             (0xB448,"STA","$04D8,X"),

             (0xA05E,"JSR","$DD72"),(0xAA80,"STA","$052C"),(0xAA87,"STA","$052E"),
             (0xAB02,"LDA","$0432"),(0xAB09,"STA","$042C"),(0xAB41,"JSR","$DEE9"),
             (0xAB46,"INC","$0501"),(0xAB60,"LDA","$042D"),(0xAB7F,"STA","$0500"),
             (0xAB88,"STA","$042D"),(0xB14E,"JSR","$B5D8"),(0xB60D,"ORA","#$03"),
             (0xB635,"STA","$0432"),(0xB63D,"JSR","$EE07"),
             (0xA9D1,"JMP","$AA03"),(0xAA06,"JSR","$B860"),(0xAA09,"CMP","#$06"),
             (0xAA0D,"JSR","$AD80"),(0xAA55,"STA","$0650,Y"),(0xAA98,"STA","$0505"),
             (0xAA9B,"JSR","$B02B"),(0xABE1,"LDA","$AC91,Y"),(0xADE6,"CMP","#$03"),
             (0xADFD,"CPY","#$05"),(0xAE75,"JSR","$AEA4"),(0xAEC6,"CMP","#$05"),
             (0xAED0,"CMP","#$04"),(0xAF15,"JSR","$AF44"),(0xAF89,"CMP","#$64"),
             (0xAFA3,"CPY","#$05"),(0xAFDE,"JSR","$AF44"),(0xB023,"CPY","#$05"),
             (0xB23C,"JSR","$B68B"),(0xB314,"JSR","$B070"),(0xB32D,"JSR","$C886"),
             (0xB336,"EOR","#$80"),(0xB338,"STA","$0628,Y"),(0xB3C4,"JSR","$B0EB"),
             (0xB3C7,"JSR","$B188"),(0xB3DE,"JSR","$B8A1"),(0xB426,"STA","$0650,Y"),
             (0xB444,"STA","$04DB,X"),(0xB457,"SBC","#$64"),(0xB474,"JSR","$B8A1"),
             (0xB4B0,"JSR","$B1E3"),(0xB505,"JSR","$B68B"),(0xB51A,"JSR","$B8A1"),
             (0xB5D1,"STA","$0650,Y"),(0xB5F5,"STA","$042F"),(0xB6C6,"STA","$042C"),
             (0xB758,"CMP","#$47"),(0xB8B0,"STA","$6FC9"),(0xB92D,"CMP","#$05")],
        13: [(0xC083,"LDA","$6F8D"),(0xC09D,"JSR","$B02B"),(0xC88E,"DEC","$051E"),
             (0xC8BF,"INC","$051F"),(0xC0E1,"LDA","$0432"),(0xC0E8,"STA","$042C"),
             (0xC0EB,"LDA","#$0F"),(0xC119,"STA","$0509"),(0xC137,"STA","$0501"),
             (0xC1F2,"STA","$0500"),(0xC1F5,"STA","$0501"),(0xDEF5,"CMP","$052C"),
             (0xDEFF,"SBC","$052E"),(0xDF02,"STA","$042F"),(0xDF07,"STA","$042D")],
    }
    for bank, entries in anchors.items():
        for pc, mnemonic, operand in entries:
            if decode(prg, bank, pc)[1:] != (mnemonic, operand):
                raise ValueError(f"Unexpected tactic logic at {bank:02X}:{pc:04X}")
    print(f"BWH_TACTICS_OK instructions={sum(map(len,anchors.values()))} lists=9 tactics=16")


def audit_personnel(prg):
    arrivals=[]
    for i,expected in enumerate((12,4,6,4)):
        ptr=int.from_bytes(block(prg,0x11,0x8D74+2*i,2),"little")+0x6000
        data=block(prg,0x11,ptr,2*expected+1)
        if data[-1]!=255 or max(data[0:-1:2])>=237 or list(data[1::2])!=sorted(data[1::2]):
            raise ValueError(f"Unexpected arrival list {i}")
        arrivals.extend(data[0:-1:2])
    years=block(prg,0x11,0x9C58,237)
    if len(set(arrivals))!=26 or (min(years),max(years))!=(102,165) or \
            tuple(block(prg,0x19,0xBD60,7))!=(5,10,20,37,80,160,201):
        raise ValueError("Unexpected officer dates or mortality thresholds")
    anchors={
        0x19:[(0xA33F,"CMP","#$02"),(0xA343,"CMP","#$05"),(0xA347,"CMP","#$06"),
              (0xA351,"STA","$0470"),(0xA390,"LDA","#$0B"),(0xA3B4,"LDA","#$0E"),
              (0xADBD,"AND","#$0F"),(0xADBF,"STA","$040A"),(0xADDD,"LDA","#$02"),
              (0xADB7,"STA","$040C"),(0xADBF,"STA","$040A"),(0xADC9,"STA","$040B"),
              (0xADDD,"LDA","#$02"),(0xADE2,"LDA","#$06"),(0xADE4,"STA","$0471"),
              (0xADF1,"LDA","#$04"),(0xADF3,"STA","$0401"),(0xAE07,"BEQ","$ADD9"),
              (0xAE12,"STA","$040C"),(0xBE60,"CPX","#$1E"),(0xBE62,"BCC","$BE48"),
              (0xBE64,"LDA","$0471"),(0xBE6C,"STA","$0402"),
              (0xAE15,"LDA","$0507"),(0xAE1C,"STA","$040A"),(0xAE26,"STA","$040B"),
              (0xAE30,"AND","#$03"),(0xAE32,"CMP","#$03"),(0xAE34,"BNE","$AE4D"),
              (0xAE36,"LDA","#$03"),(0xAE38,"STA","$0470"),(0xAE3B,"LDA","#$06"),
              (0xAE3D,"STA","$0471"),(0xAE40,"LDA","#$0B"),(0xAE42,"STA","$0472"),
              (0xAE45,"LDA","#$00"),(0xAE47,"STA","$0473"),(0xAE4A,"JMP","$ADF1"),
              (0xA3CE,"LDA","#$0C"),(0xAEDD,"LDY","$0470"),(0xAEF2,"LDA","($10),Y"),
              (0xAF04,"CMP","#$01"),(0xAF12,"CMP","$6F00"),(0xAF36,"CPX","#$0A"),
              (0xAF42,"STA","($00),Y"),(0xAF50,"ORA","#$02"),(0xAF5A,"BEQ","$AF19"),
              (0xAF62,"STA","$042C"),(0xAF69,"STA","$042D"),(0xAF9C,"LDA","$0081"),
              (0xAFB0,"INC","$0402"),(0xAFD9,"LDA","$0081"),(0xBCAD,"CMP","$6F03"),
              (0xBCC0,"CMP","$040B"),(0xBCD7,"JSR","$BD28"),(0xBCEC,"STA","$042C"),
              (0xBD1A,"JSR","$BD28"),(0xBD3A,"LDA","$6F00"),(0xBD3E,"SBC","($02),Y"),
              (0xBD42,"CMP","#$06"),(0xBD49,"LDA","$BD60,Y"),(0xBD4F,"LDA","#$C8"),
              (0xBD51,"JSR","$E862"),(0xBD54,"CMP","$000C"),(0xBD5B,"JSR","$BDBB"),
              (0xBD78,"LDA","$0081"),(0xBDCA,"ORA","#$03"),(0xBDDE,"STA","($00),Y"),
              (0xBDE0,"JSR","$BD86"),(0xBDFC,"ORA","#$07"),(0xBE1A,"STA","$042C"),
              (0xBE52,"CMP","$040A"),(0xBE5D,"BNE","$BE70"),(0xBE67,"STA","$0401"),
              (0xBF1F,"STA","$040D"),(0xBF98,"STA","($00),Y"),(0xBFA1,"JSR","$C101")],
        0x1A:[(0xC06A,"CMP","#$1F"),(0xC071,"CMP","#$14"),(0xC094,"CMP","$040D"),
              (0xC09D,"AND","#$FC"),(0xC0A3,"LDA","$040E"),(0xC0D3,"LDA","#$07"),
              (0xC0DD,"STA","$042C"),(0xC0FD,"DEC","$0402"),(0xC3A3,"STA","($00),Y")],
    }
    for bank,entries in anchors.items():
        for pc,mnemonic,operand in entries:
            if decode(prg,bank,pc)[1:] != (mnemonic,operand):
                raise ValueError(f"Unexpected personnel logic at {bank:02X}:{pc:04X}")
    print(f"BWH_PERSONNEL_OK instructions={sum(map(len,anchors.values()))} arrivals=26 years=237")


def audit_income(prg):
    for pc in (0xA524,0xA6E9):
        if tuple(block(prg,0x19,pc,6))!=(100,60,60,3,3,4):
            raise ValueError(f"Unexpected income parameters at 19:{pc:04X}")
    anchors=[(0xA2E0,"CMP","#$03"),(0xA2E4,"LDA","#$06"),(0xA2F2,"CMP","#$09"),
             (0xA2F6,"LDA","#$07"),(0xA425,"JSR","$A429"),(0xA429,"LDA","#$1D"),
             (0xA43B,"LDY","#$06"),(0xA446,"LDY","#$0E"),(0xA45D,"LDY","$6F02"),
             (0xA460,"LDA","$A527,Y"),(0xA466,"JSR","$EAA5"),(0xA470,"ADC","$A524,Y"),
             (0xA48B,"JSR","$EC22"),(0xA4A0,"LDA","#$50"),(0xA4AA,"JSR","$EAA5"),
             (0xA4AD,"LDY","#$0B"),(0xA4DB,"JSR","$EC22"),(0xA4F0,"LDA","#$64"),
             (0xA4FA,"JSR","$EAA5"),(0xA4FD,"LDY","#$02"),(0xA511,"JSR","$A52A"),
             (0xA52D,"SBC","#$10"),(0xA532,"SBC","#$27"),(0xA536,"LDA","#$27"),
             (0xA53B,"LDA","#$0F"),(0xA5EA,"JSR","$A5EE"),(0xA5EE,"LDA","#$1D"),
             (0xA60B,"LDY","#$08"),(0xA625,"LDA","$A6EC,Y"),(0xA635,"ADC","$A6E9,Y"),
             (0xA665,"LDA","#$3C"),(0xA6C2,"LDY","#$04"),(0xA6D6,"JSR","$A52A")]
    # Same control brackets in both routines.
    for start in (0xA4B3,0xA678):
        for i,rate in enumerate((50,60,70,80,90,100)):
            anchors.append((start+6*i,"LDY",f"#${rate:02X}"))
        for i,limit in enumerate((51,71,81,91,100)):
            anchors.append((start+6*i+2,"CMP",f"#${limit:02X}"))
    for pc,mnemonic,operand in anchors:
        if decode(prg,0x19,pc)[1:]!=(mnemonic,operand):
            raise ValueError(f"Unexpected income logic at 19:{pc:04X}")
    print(f"BWH_INCOME_OK instructions={len(anchors)} settings=3 months=4,10")


def audit_disasters(prg):
    # 19:A29C dispatches event 08 to A6EF and 09 to A9A0.
    if block(prg,0x19,0xA2AC,4)!=bytes.fromhex("ef a6 a0 a9"):
        raise ValueError("Unexpected seasonal event dispatch")
    drought=(1,2,5,6,7,8,9,13,17,21,24,25,26,28,29,255)
    flood=(0,3,4,10,11,12,14,15,16,18,19,20,22,23,27,255)
    if tuple(block(prg,0x19,0xA8C0,32))!=drought+flood:
        raise ValueError("Unexpected disaster city lists")
    anchors=[
        (0xA30F,"CMP","#$07"),(0xA313,"CMP","#$08"),(0xA317,"LDA","#$08"),
        (0xA325,"CMP","#$04"),(0xA329,"CMP","#$05"),(0xA32D,"LDA","#$09"),
        (0xA6FD,"LDY","#$00"),(0xA6FF,"JSR","$A896"),(0xA770,"JSR","$A8E0"),
        (0xA776,"CMP","#$0A"),(0xA786,"JMP","$A81B"),(0xA842,"STA","$0470"),
        (0xA848,"STA","$0471"),(0xA873,"LDA","$0081"),(0xA87C,"CMP","#$0A"),
        (0xA888,"STA","$0470"),(0xA8A5,"JSR","$E856"),(0xA8A8,"CMP","#$06"),
        (0xA8B0,"LDA","$A8C0,Y"),(0xA8B3,"STA","$042D,X"),(0xA8BB,"CPX","#$10"),
        (0xA8E4,"LDX","#$0A"),(0xA8E6,"LDY","#$0A"),(0xA8E8,"CMP","#$63"),
        (0xA8F0,"CMP","#$50"),(0xA8F8,"CMP","#$32"),(0xA900,"CMP","#$14"),
        (0xA908,"CMP","#$01"),(0xA91A,"JSR","$E856"),(0xA91D,"CMP","#$06"),
        (0xA91F,"BCS","$A91A"),(0xA922,"ADC","$0011"),(0xA931,"SBC","$0011"),
        (0xA934,"STA","($00),Y"),(0xA9AE,"LDY","#$10"),(0xA9B0,"JSR","$A896"),
        (0xAA21,"JSR","$A8E0"),(0xAA27,"CMP","#$0A"),(0xAA37,"JMP","$AA9A"),
        (0xAA61,"JSR","$A93E"),(0xAA7F,"JSR","$A93E"),(0xAA97,"JSR","$A93E"),
        (0xAAC1,"STA","$0470"),(0xAAC7,"STA","$0471"),(0xAAF2,"LDA","$0081"),
        (0xAAFB,"CMP","#$0A"),(0xAB07,"STA","$0470")]
    for pc,mnemonic,operand in anchors:
        if decode(prg,0x19,pc)[1:] != (mnemonic,operand):
            raise ValueError(f"Unexpected seasonal event logic at 19:{pc:04X}")
    if decode(prg,0x1f,0xE859)[1:] != ("AND","#$07"):
        raise ValueError("Unexpected random draw at 1F:E859")
    print(f"BWH_DISASTERS_OK instructions={len(anchors)+1} drought=15 flood=15")


def audit_duel(prg):
    for pc,entries in (
        (0xB118,(0xB144,0xB34F,0xB5C8,0xB8C7,0xBA6D,0xBC3B,0xBCE9,0xBE78,0xC08A,0xC116,
                 0xB144,0xB144,0xB144,0xC21C,0xC2F6,0xC464,0xC498,0xC689,0xC949,0xCB9E,0xCC87,0xCD3C)),
        (0xB355,(0xB361,0xB3F0,0xB407,0xB47E,0xB552,0xB569))):
        if block(prg,0x17,pc,len(entries)*2)!=b"".join(n.to_bytes(2,"little") for n in entries):
            raise ValueError(f"Unexpected duel dispatch at 17:{pc:04X}")
    if tuple(block(prg,0x17,0xB461,10))!=(0,1,2,3,4,5,6,255,255,255) or \
            tuple(block(prg,0x17,0xB5BB,4))!=(0,1,255,255):
        raise ValueError("Unexpected duel menu")
    anchors={
        0x17:[(0xB442,"STA","$04BF"),(0xB445,"CMP","#$04"),(0xB44C,"LDA","$04B5,Y"),
              (0xB44F,"AND","#$7F"),(0xB451,"BNE","$B45B"),(0xB456,"LDA","#$2C"),
              (0xB48D,"LDA","#$10"),(0xB4A9,"LDA","#$04"),(0xB4C6,"LDA","#$11"),
              (0xB4E2,"JSR","$D262"),(0xB4EB,"LDA","#$06"),(0xB4FE,"LDA","#$05"),
              (0xB520,"LDA","#$12"),(0xB53C,"LDA","#$07"),(0xB547,"LDA","#$08"),
              (0xB5A2,"ADC","#$07"),(0xB5A4,"STA","$04BF"),(0xB5B5,"LDA","#$2B"),
              (0xB8DF,"AND","#$7F"),(0xB8E7,"ADC","#$14"),(0xB909,"LDA","$04BF"),
              (0xB918,"LDA","#$03"),(0xB925,"JSR","$EA7C"),(0xB92B,"CMP","#$06"),
              (0xB932,"CMP","#$1E"),(0xB939,"ASL","A"),(0xB940,"JSR","$E87A"),
              (0xB945,"CMP","#$15"),(0xB949,"ADC","#$0A"),(0xB95C,"STA","$04B1,Y"),
              (0xB968,"CMP","$04C5,Y"),(0xBAE4,"STA","$04AA"),(0xBB26,"JSR","$E843"),
              (0xBB2E,"LDA","#$09"),(0xBB5B,"LDA","#$0A"),(0xBB5D,"JSR","$E862"),
              (0xBB61,"ADC","#$05"),(0xBB63,"STA","$042F"),(0xBB89,"STA","($00),Y"),
              (0xBBB0,"LDA","($00),Y"),(0xBC24,"STA","$0515,Y"),(0xBC30,"LDA","#$0F"),
              (0xBF05,"JSR","$E856"),(0xBF11,"LDA","$BFB2,X"),(0xBF14,"STA","$04BF"),
              (0xBF18,"ADC","#$33"),(0xBF1A,"STA","$04BE"),(0xBF21,"ADC","#$2F"),
              (0xBF23,"STA","$04BD"),(0xBF4F,"STA","$0515,Y"),(0xBF68,"STA","$0515"),
              (0xBF6B,"STA","$0517"),(0xBF9D,"LDA","#$04"),(0xBF9F,"STA","$0515,Y")],
        0x18:[(0xC08F,"STA","$04B5,Y"),(0xC0D3,"CMP","#$6E"),(0xC0D7,"LDA","#$2F"),
              (0xC0F6,"STA","$04B5,Y"),(0xC0FE,"LDA","#$2E"),(0xC103,"LDA","#$2D"),
              (0xC15F,"JSR","$D299"),(0xC164,"JSR","$D13D"),(0xC167,"LDA","$0081"),
              (0xC19C,"JSR","$D299"),(0xC1A1,"JSR","$D13D"),(0xC1A4,"LDA","$0081"),
              (0xD154,"LDA","#$61"),(0xD159,"LDA","#$D1"),
              (0xD299,"LDA","$0304"),(0xD2A0,"LDA","$0300"),
              (0xC176,"STA","$04AA"),(0xC1B6,"CMP","#$02"),(0xC1BA,"STA","$04A9"),
              (0xC1BD,"DEC","$04A9"),(0xC1C0,"LDA","#$07"),(0xC1C8,"CMP","#$04"),
              (0xC46E,"LDA","$04AD"),(0xC471,"STA","$0514"),(0xC477,"STA","$0516"),
              (0xC494,"JMP","$ECBF")],
    }
    for bank,entries in anchors.items():
        for pc,mnemonic,operand in entries:
            if decode(prg,bank,pc)[1:] != (mnemonic,operand):
                raise ValueError(f"Unexpected duel logic at {bank:02X}:{pc:04X}")
    print(f"BWH_DUEL_RULES_OK instructions={sum(map(len,anchors.values()))} commands=7 plans=2")


def audit_villages(prg):
    if block(prg,13,0xDB9E,128)!=prg[0x1174B:0x1174B+128]:
        raise ValueError("Movement and display terrain types differ")
    if (block(prg,12,0xA823,24)!=bytes.fromhex("03050500 04040400 02030300 05060300 05030600 06060600") or
        block(prg,12,0xA83F,24)!=bytes.fromhex("02030300 03030300 01020200 03050200 03020400 04040400")):
        raise ValueError("Unexpected march costs")
    for bank,pc,op,value in (
        (12,0xA699,"JSR","$D6B6"),(12,0xA6AF,"JSR","$DB46"),(12,0xA6B2,"JSR","$A7E7"),
        (12,0xA6FF,"JSR","$A7E7"),(12,0xA732,"CMP","#$0F"),(12,0xA75B,"JSR","$A7E7"),
        (12,0xA798,"CMP","#$0F"),(12,0xA7C1,"JSR","$A7E7"),(12,0xA7F1,"LDY","#$0B"),
        (12,0xA7F7,"AND","#$03"),(12,0xA804,"LDA","$063C,X"),(12,0xA807,"CMP","#$06"),
        (12,0xA813,"SBC","$A823,Y"),(12,0xA81F,"SBC","$A83F,Y"),(12,0xA86F,"STA","$0542,Y"),
        (13,0xD6B6,"LDY","#$13"),(13,0xD6B8,"LDA","$0600,Y"),(13,0xD6C0,"LDA","$0614,Y"),
        (13,0xDB49,"CMP","#$06"),(13,0xDB4D,"LDA","#$02")):
        if decode(prg,bank,pc)[1:]!=(op,value):
            raise ValueError(f"Unexpected march instruction {bank:02X}:{pc:04X}")
    print("BWH_MARCH_OK instructions=20 costs=48")
    if (block(prg,0x0C,0xA260,7)!=bytes.fromhex("a0 39 20 07 ee 12 a0") or
        block(prg,0x19,0xB4DF,20)!=bytes.fromhex("08 b5 2d b5 07 b5 a6 b5 30 b6 4d b6 30 b7 70 b7 f3 b4 07 b5")):
        raise ValueError("Unexpected battlefield officer display")
    phases=(0xC0D5,0xC1EB,0xC2C0,0xC392,0xC3E9,0xC4B8,0xC543,0xC62E,0xC7B0,0xC7C8)
    if (block(prg,0x0C,0xA040,2)!=bytes.fromhex("fc c1") or
        block(prg,0x0D,0xC1FC,7)!=bytes.fromhex("a0 28 20 07 ee 09 a0") or
        block(prg,9,0xC0C1,20)!=b"".join(n.to_bytes(2,"little") for n in phases)):
        raise ValueError("Unexpected village dispatch")
    anchors={
        0x19:[(0xA012,"JMP","$B2D7"),(0xB365,"JSR","$B4BF"),(0xB37B,"CMP","#$0A"),
              (0xB4C2,"LDA","$0410,Y"),(0xB4C5,"CMP","#$ED"),(0xB4CA,"JSR","$F2D7"),
              (0xB730,"LDY","#$0A"),(0xB737,"AND","#$1F"),(0xB753,"AND","#$07")],
        0x0C:[(0xA0FD,"AND","#$02"),(0xA101,"JSR","$D68A"),(0xA105,"BMI","$A117"),
              (0xA107,"STY","$0509"),(0xA10A,"STY","$050A"),(0xA10D,"LDA","#$01"),
              (0xA23D,"LDA","$0664,Y"),(0xA240,"STA","$0410"),(0xA26E,"AND","#$03"),
              (0xA289,"STA","$0500"),(0xA28C,"STA","$0501"),
              (0xA4B5,"LDY","$0509"),(0xA4B8,"LDA","$0600,Y"),(0xA4BD,"LDA","$0614,Y"),
              (0xA4CA,"CMP","#$05"),(0xA4D6,"LDA","$050F"),(0xA4DB,"BEQ","$A504"),
              (0xA4DD,"LDY","#$31"),(0xA4E2,"LDA","$050E"),(0xA4EA,"ADC","$00"),
              (0xA4EF,"LDA","$9BA4,Y"),(0xA4F6,"LDA","$9BA5,Y"),(0xA4FB,"BEQ","$A508"),
              (0xA500,"CPX","#$03"),(0xA508,"STX","$0470"),(0xA512,"LDA","#$09"),
              (0xA514,"STA","$0500"),(0xA517,"STA","$0501")],
        8:[(0xA009,"JMP","$C0BB")],
        9:[(0xC0BB,"LDA","$0501"),(0xC0BE,"JSR","$EADE"),(0xC80E,"BNE","$C802"),
           (0xC818,"LDA","$0470"),(0xC82B,"LDA","#$05"),(0xC83A,"LDA","#$03"),
           (0xC12E,"LDA","$050E"),(0xC133,"ADC","#$C0"),(0xC138,"LDA","#$8F"),
           (0xC147,"LDA","$0522,X"),(0xC157,"STA","$0492"),(0xC16F,"LDY","#$01"),
           (0xC181,"LDA","$0526,X"),(0xC1B7,"JSR","$EAA5"),(0xC1C8,"ADC","$0005"),
           (0xC1CB,"STA","$0490"),(0xC231,"LDA","#$64"),(0xC250,"LDA","$0492"),
           (0xC25B,"JSR","$EAA5"),(0xC268,"STA","$0526,X"),(0xC27F,"ADC","$048E"),
           (0xC29B,"LDA","#$0F"),(0xC2A0,"LDA","#$27"),(0xC308,"LDA","$0492"),
           (0xC328,"LDA","#$64"),(0xC332,"JSR","$EAA5"),(0xC348,"SBC","$048E"),
           (0xC362,"ADC","$042C"),(0xC37E,"LDA","#$0F"),(0xC383,"LDA","#$27"),
           (0xC3B8,"JSR","$F387"),(0xC3C2,"BNE","$C3CE"),(0xC3CE,"LDA","#$32"),
           (0xC44E,"SBC","#$32"),(0xC45B,"JSR","$E85C"),(0xC45E,"CMP","#$0B"),
           (0xC460,"BCS","$C45B"),(0xC463,"ADC","#$23"),(0xC484,"ADC","$042C"),
           (0xC49F,"STA","($00),Y"),(0xC4F9,"LDA","$C525,Y"),(0xC4FF,"JSR","$C851"),
           (0xC67E,"LDA","$044C,Y"),(0xC6AA,"BCS","$C6B9"),(0xC6B9,"JSR","$C73B"),
           (0xC703,"ORA","$044C"),(0xC706,"STA","($00),Y"),(0xC70F,"SBC","$042C"),
           (0xC751,"CMP","#$26"),(0xC761,"CMP","#$99"),(0xC772,"CMP","#$5A"),
           (0xC783,"CMP","#$5A"),(0xC796,"LDA","$6FE1"),(0xC7A4,"STA","$6FE1"),
           (0xC867,"LDA","$C8DE,Y"),(0xC880,"LDA","$C89E,Y"),(0xC940,"LDA","$0504"),
           (0xC945,"LDX","#$02")],
    }
    for bank,entries in anchors.items():
        for pc,mnemonic,operand in entries:
            if decode(prg,bank,pc)[1:]!=(mnemonic,operand):
                raise ValueError(f"Unexpected village code at {bank:02X}:{pc:04X}")
    counts=[0,0,0]
    items=set()
    for city in range(30):
        seen=set()
        for service in range(3):
            x,y=block(prg,0x11,0x9BA4+6*city+2*service,2)
            if (x,y)==(255,255):
                continue
            if x>=32 or y>=20 or y==15 or (x,y) in seen:
                raise ValueError(f"Unexpected site {city}/{service}")
            seen.add((x,y))
            counts[service]+=1
            if service==0 and 0 in block(prg,0x10,0x8FC0+2*city,2):
                raise ValueError(f"Missing rice rate for {city}")
            if service==1:
                tier=block(prg,9,0xC525+city,1)[0]
                items.update(block(prg,9,0xC8DE+16*tier,16))
    if counts!=[21,21,25] or len(items)!=25:
        raise ValueError("Unexpected village count or inventory")
    print(f"BWH_VILLAGES_OK instructions={sum(map(len,anchors.values()))} sites={sum(counts)} goods={len(items)}")


def audit_garrison(prg):
    steps=(0xD2E1,0xD310,0xD34B,0xD3AF,0xD3D7,0xD3F7,0xD462)
    if block(prg,0x0C,0xA04A,2)!=bytes.fromhex("cd d2") or block(prg,0x0D,0xD2D3,14)!=b"".join(n.to_bytes(2,"little") for n in steps):
        raise ValueError("Unexpected garrison dispatch")
    anchors={
        0x0E:[(0xA2B9,"LDA","$0560"),(0xA2BF,"STA","$0514"),(0xA2C4,"STA","$0515"),
              (0xA2C7,"LDA","$0561"),(0xA2CA,"STA","$0516"),(0xA2CF,"STA","$0517"),
              (0xA307,"LDA","$0561"),(0xA30D,"STA","$0516"),(0xA312,"STA","$0517")],
        0x0F:[(0xAD74,"LDA","$0562"),(0xAD79,"LDA","$0563"),(0xAD7C,"BEQ","$ADAA"),
              (0xADAA,"LDA","$0560"),(0xADAD,"STA","$04AE"),(0xADB0,"LDA","$0561"),
              (0xADB3,"STA","$04AD")],
        0x18:[(0xC30E,"LDA","$04AD"),(0xC311,"STA","$0514"),(0xC314,"LDA","$04AE"),
              (0xC317,"STA","$0516")],
        8:[(0xBAF8,"LDA","$0514"),(0xBAFB,"BEQ","$BB0F"),(0xBB0F,"LDA","#$0E"),
           (0xBB19,"LDA","#$11"),(0xBB1B,"STA","$050B"),(0xBB50,"LDA","$0514"),
           (0xBB53,"BNE","$BB65"),(0xBB65,"LDA","#$0E"),(0xBB6F,"LDA","#$02"),(0xBB71,"STA","$050B"),
           (0xBB99,"JSR","$C027"),(0xBBA5,"JSR","$BBB8"),(0xBBBD,"LDA","$050E"),
           (0xBBC3,"LDA","$0514"),(0xBBC6,"BNE","$BBDF"),(0xBBC8,"LDA","$0507"),
           (0xBBCB,"LSR","A"),(0xBBCC,"LSR","A"),(0xBBCD,"LSR","A"),(0xBBCE,"LSR","A"),
           (0xBBD8,"AND","#$F0"),(0xBBDA,"ORA","$0002"),(0xBBDD,"STA","($00),Y")],
        9:[(0xC039,"JSR","$C07A"),(0xC046,"BEQ","$C057"),(0xC055,"BNE","$C06A"),
           (0xC07F,"ADC","$0526,X"),(0xC08E,"JSR","$C0A5"),(0xC096,"ADC","$0522,X"),
           (0xC0A8,"SBC","#$10"),(0xC0AD,"SBC","#$27"),(0xC0AF,"BCC","$C0BA"),
           (0xC0B1,"LDA","#$27"),(0xC0B3,"STA","($00),Y"),(0xC0B6,"LDA","#$0F"),(0xC0B8,"STA","($00),Y")],
        0x0D:[(0xC6EE,"CMP","$0560"),(0xC6F5,"LDA","$052E,Y"),(0xC6FA,"LDA","$052C,Y"),
              (0xDD82,"STA","$0514"),(0xDD9E,"STA","$0514"),(0xDE87,"LDA","$0628,Y"),
              (0xDE96,"CPY","#$14"),(0xCD36,"BNE","$CD46"),(0xCD40,"LDA","#$0F"),
              (0xD0FD,"AND","#$10"),(0xD0FF,"BNE","$D134"),(0xD11E,"LDA","$6F47,Y"),
              (0xD151,"LDA","$6F5B,Y"),(0xD2E4,"JSR","$D0E1"),(0xD2EF,"CPX","#$0B"),
              (0xD2F1,"BCS","$D304"),(0xD2F3,"JSR","$D48D"),(0xD304,"LDA","#$DF"),
              (0xD33C,"JSR","$BB84"),(0xD345,"LDA","#$1E"),(0xD396,"CMP","#$0A"),
              (0xD3C8,"JSR","$D0E1"),(0xD425,"JSR","$D167"),(0xD449,"BEQ","$D473"),
              (0xD486,"JSR","$D1F9"),(0xD489,"JMP","$D2E1"),(0xD498,"JSR","$D4A3"),
              (0xD4AE,"JSR","$BC11"),(0xD4BA,"STA","($00),Y")],
    }
    for bank,entries in anchors.items():
        for pc,mnemonic,operand in entries:
            if decode(prg,bank,pc)[1:]!=(mnemonic,operand):
                raise ValueError(f"Unexpected garrison logic at {bank:02X}:{pc:04X}")
    print(f"BWH_GARRISON_OK instructions={sum(map(len,anchors.values()))} phases=7")


def audit_spoils(prg):
    if block(prg,9,0xD3D8,22)!=bytes.fromhex("a1 63 a7 16 c4 db ea 6b ce eb b7 18 37 70 d5 6e 67 c5 56 5d 6d ff"):
        raise ValueError("Unexpected officer growth list")
    exits=(0xC797,0xC798,0xC799,0xC7DB,0xC81F,0xC81F,0xC81F,0xC81F)
    if block(prg,0x0D,0xC787,16)!=b"".join(pc.to_bytes(2,"little") for pc in exits):
        raise ValueError("Unexpected officer disposition dispatch at 0D:C787")
    anchors={
        0x17:[(0xBBB2,"BEQ","$BBB7"),(0xBBE2,"LDA","#$02"),(0xBBE4,"STA","$0515,Y"),
              (0xBBF0,"LDA","#$0E"),(0xBE5A,"LDA","#$03"),(0xBE5C,"STA","$0515,Y"),
              (0xBF9A,"EOR","#$02"),(0xBF9D,"LDA","#$04"),(0xBF9F,"STA","$0515,Y")],
        9:[(0xD39E,"CMP","#$03"),(0xD3A2,"LDY","#$00"),(0xD3A7,"CMP","#$04"),
           (0xD3AB,"LDY","#$0B"),(0xD3B0,"CMP","#$05"),(0xD3B4,"LDY","#$11"),
           (0xD3B9,"CMP","#$06"),(0xD3BD,"LDY","#$14"),(0xD3C4,"STA","$042D"),
           (0xD3C8,"LDA","$D3D8,Y"),(0xD3CF,"CMP","$042C"),(0xD3D2,"BEQ","$D3C7")],
        0x0D:[(0xC6CA,"LDA","$042D"),(0xC6CF,"BNE","$C6E0"),(0xC6E2,"STA","$042D"),
              (0xC6E5,"LDA","#$4B"),(0xC72D,"STA","$042F"),(0xC732,"STA","$042D"),
              (0xC782,"AND","#$07"),(0xC7DB,"LDA","$0628,Y"),(0xC7DE,"BPL","$C7F9"),
              (0xC7F0,"STA","$6F47,X"),(0xC7F3,"INC","$0520"),(0xC809,"STA","$6F5B,X"),
              (0xC80C,"INC","$0521"),(0xC81C,"JMP","$C7D0"),(0xC81F,"JSR","$C886"),
              (0xC825,"EOR","#$80"),(0xC827,"STA","$0628,Y"),(0xDD74,"LDA","$0664"),
              (0xDD7B,"LDA","$0628"),(0xDD7E,"BPL","$DD8F"),(0xDD90,"LDA","$066E"),
              (0xDD97,"LDA","$0632"),(0xDD9A,"BMI","$DDAB")],
        0x18:[(0xC311,"STA","$0514"),(0xC317,"STA","$0516"),(0xC31F,"CMP","#$02"),
              (0xC328,"CMP","#$02"),(0xC332,"STY","$04BD"),(0xC363,"CMP","#$83"),
              (0xC36A,"CMP","#$AD"),(0xC371,"CMP","#$B6"),(0xC378,"CMP","#$DE"),
              (0xC382,"AND","#$01"),(0xC38B,"JSR","$F368"),(0xC392,"CMP","$0514,X"),
              (0xC3A0,"CMP","#$07"),(0xC3AA,"LDA","#$64"),(0xC3AC,"JSR","$E862"),
              (0xC3AF,"CMP","#$1E"),(0xC3B1,"BCS","$C3A4"),(0xC3B3,"LDA","#$06"),
              (0xC3D0,"AND","#$F0"),(0xC3D2,"CMP","#$20"),(0xC3D4,"BCS","$C3A4"),
              (0xC3D6,"LDA","#$07"),(0xC3E3,"LDA","#$64"),(0xC3E5,"JSR","$E862"),
              (0xC3E8,"CMP","#$32"),(0xC3EA,"BCS","$C3A4"),(0xC3F1,"STA","$6FE1"),
              (0xC3F4,"LDA","#$0E"),(0xC401,"LDA","#$05"),(0xC414,"STA","$042C"),
              (0xC41E,"AND","#$E0"),(0xC423,"STA","($00),Y"),(0xC437,"STA","$042C"),
              (0xC441,"AND","#$1F"),(0xC443,"ORA","#$E0"),(0xC445,"STA","($00),Y")],
    }
    for bank,entries in anchors.items():
        for pc,mnemonic,operand in entries:
            if decode(prg,bank,pc)[1:]!=(mnemonic,operand):
                raise ValueError(f"Unexpected duel result at {bank:02X}:{pc:04X}")
    print(f"BWH_SPOILS_OK instructions={sum(map(len,anchors.values()))} equipment=5")


def audit_armory(prg):
    anchors = {
        0x1C: [(0xC0B9,"LDA","#$12"),(0xC7A3,"LDA","$C801,Y"),(0xC7AB,"JSR","$EE07"),
               (0xC7B3,"CMP","#$1B"),(0xC7BA,"CMP","#$10"),(0xC7C0,"STA","$044F"),
               (0xC7C5,"STA","$0435"),(0xC7CA,"STA","$0436"),(0xC841,"LDA","$9B12,Y"),
               (0xC953,"LDA","$044C,Y"),(0xC983,"BCC","$C9B2"),(0xC985,"JSR","$CA6B"),
               (0xC9EF,"JSR","$D5BD"),(0xCA03,"STA","$6FE1"),(0xCA0E,"CMP","#$18"),
               (0xCA2A,"LDY","#$0A"),(0xCA34,"STA","($00),Y"),(0xCA41,"SBC","$042C"),
               (0xCA49,"SBC","$042D"),(0xCA80,"LDA","$0002"),(0xCA83,"CMP","#$26"),
               (0xCA93,"CMP","#$99"),(0xCAA4,"CMP","#$5B"),(0xCAB5,"CMP","#$5B"),
               (0xCAC8,"LDA","$6FE1")],
        0x08: [(0xA01E,"JMP","$C851")],
        0x09: [(0xC867,"LDA","$C8DE,Y"),(0xC880,"LDA","$C89E,Y"),(0xC887,"LDA","$C89E,Y")],
        0x0F: [(0xC92C,"JSR","$C991"),(0xC961,"JSR","$C991"),
               (0xCA0C,"LDA","$CA1F,Y"),(0xCA17,"LDA","$CA37,X")],
        0x17: [(0xB253,"LDA","$B2C0,Y"),(0xB25C,"LDA","$B2C0,Y"),
               (0xBA30,"LDA","$0570,Y"),(0xBA3F,"LDA","$056E,Y")],
    }
    for bank, entries in anchors.items():
        for pc, mnemonic, operand in entries:
            if decode(prg, bank, pc)[1:] != (mnemonic, operand):
                raise ValueError(f"Unexpected armory logic at {bank:02X}:{pc:04X}")
    tiers = []
    goods = set()
    for city, kind in enumerate(block(prg, 0x1C, 0xC025, 30)):
        if 0 not in block(prg, 0x1C, 0xC10E + 4 * kind, 4):
            continue
        tier = block(prg, 0x1C, 0xC801 + city, 1)[0]
        tiers.append(tier)
        for category in range(4):
            row = list(block(prg, 9, 0xC8DE + tier * 16 + category * 4, 4))
            if city == 27 and row[0] == 16:
                row[3] = 23
            for item in row:
                price = int.from_bytes(block(prg, 9, 0xC89E + item * 2, 2), 'little')
                if item // 8 != category or not 0 < price <= 400:
                    raise ValueError("Unexpected armory item or price")
                goods.add(item)
    if len(tiers) != 22 or set(tiers) != {0, 1, 2} or goods.intersection({15, 22, 23, 30}) != {15, 23}:
        raise ValueError("Unexpected special stock")
    print(f"BWH_ARMORY_OK instructions={sum(map(len, anchors.values()))} stores={len(tiers)} goods={len(goods)}")


def audit_facilities(prg):
    anchors = [
        (0xC017, "LDA", "$C025,Y"), (0xC01A, "STA", "$0470"), (0xC04D, "JSR", "$DCD0"),
        (0xC098, "LDA", "$C10E,Y"), (0xC0E1, "JSR", "$DC7C"), (0xC186, "LDY", "#$10"),
        (0xC18A, "BEQ", "$C1A1"), (0xC47B, "JSR", "$DA04"), (0xC484, "LDA", "$048E"),
        (0xC4A8, "JSR", "$D5BD"), (0xC4B4, "LDA", "#$64"), (0xC4C7, "JSR", "$EBE9"),
        (0xC4E9, "STA", "($00),Y"), (0xC4FF, "JSR", "$DDDC"), (0xC55B, "LDY", "#$02"),
        (0xC58F, "JSR", "$D5BD"), (0xC5A9, "STA", "($00),Y"), (0xC601, "JSR", "$E85C"),
        (0xC604, "CMP", "#$0B"), (0xC611, "JSR", "$F387"), (0xC658, "JSR", "$E856"),
        (0xC65B, "CMP", "#$05"), (0xC696, "JSR", "$F2D7"), (0xC69D, "CMP", "#$50"),
        (0xC6A1, "CMP", "#$3D"), (0xC6A5, "LDA", "#$0A"), (0xC6AC, "CMP", "#$1F"),
        (0xC6B0, "LDA", "#$14"), (0xC6B7, "LDA", "#$1E"), (0xC6BB, "STA", "$042C"),
        (0xDCA7, "JSR", "$F387"), (0xDCB4, "JSR", "$F2D7"), (0xDCB9, "CMP", "$000B"),
        (0xDCD3, "CMP", "#$06"), (0xDCD7, "CMP", "#$09"),
    ]
    for pc, mnemonic, operand in anchors:
        if decode(prg, 0x1C, pc)[1:] != (mnemonic, operand):
            raise ValueError(f"Unexpected facility logic at 1C:{pc:04X}")
    rows = []
    for kind in block(prg, 0x1C, 0xC025, 30):
        row = block(prg, 0x1C, 0xC10E + kind * 4, 4)
        count = 2 if kind < 6 else 3 if kind < 9 else 4
        if kind > 9 or list(row[:count]) != sorted(set(row) - {255}) or max(row[:count]) > 3:
            raise ValueError("Unexpected facility table")
        rows.append(row[:count])
    totals = tuple(sum(i in row for row in rows) for i in range(4))
    if totals != (22, 14, 23, 23) or list(rows[14]) != [2, 3]:
        raise ValueError("Unexpected city facilities")
    print(f"BWH_FACILITIES_OK instructions={len(anchors)} cities={len(rows)} services={totals}")


def audit_rewards(prg):
    # 1B:B759, menu index 1. The two effects use different people and RNG timing.
    anchors = [
        (0xBA61, "CMP", "#$64"), (0xBA8B, "JSR", "$BF89"), (0xBAA4, "JSR", "$BF89"),
        (0xBB23, "JSR", "$BF89"), (0xBB9C, "JSR", "$BFA0"), (0xBBE5, "CMP", "#$5A"),
        (0xBC26, "JSR", "$DD4F"), (0xBC48, "JSR", "$EAA5"), (0xBC67, "JSR", "$EAA5"),
        (0xBC7C, "JSR", "$E850"), (0xBC9B, "JSR", "$EAA5"), (0xBCAF, "JSR", "$E856"),
        (0xBCB2, "CMP", "#$07"), (0xBCC9, "JSR", "$DB72"), (0xBCCF, "STA", "$042C"),
        (0xBCE6, "JSR", "$D5BD"), (0xBD05, "STA", "($00),Y"), (0xBD11, "LDY", "#$10"),
        (0xBD18, "STA", "($00),Y"), (0xBD20, "LDY", "#$03"), (0xBD3C, "LDA", "#$63"),
        (0xBD3E, "STA", "($00),Y"), (0xBD89, "JSR", "$BFA0"), (0xBDDD, "JSR", "$BFA0"),
        (0xBDF7, "BEQ", "$BDAB"), (0xBE19, "JSR", "$D5BD"), (0xBE39, "STA", "($00),Y"),
        (0xBE4B, "STA", "($00),Y"), (0xBE5B, "LDY", "#$11"), (0xBE62, "LDY", "#$04"),
        (0xBE81, "JSR", "$EBE9"), (0xBE84, "LDA", "#$D0"), (0xBE89, "LDA", "#$07"),
        (0xBE8E, "JSR", "$DB72"), (0xBE91, "JSR", "$E856"), (0xBE96, "BEQ", "$BE91"),
        (0xBEAB, "JSR", "$DB72"), (0xBEC2, "LDY", "#$0B"), (0xBEDF, "LDA", "#$64"),
        (0xBEE7, "STA", "($00),Y"),
    ]
    for pc, mnemonic, operand in anchors:
        if decode(prg, 0x1B, pc)[1:] != (mnemonic, operand):
            raise ValueError(f"Unexpected reward logic at 1B:{pc:04X}")
    print(f"BWH_REWARDS_OK instructions={len(anchors)}")


def audit_transfer(prg):
    # 1B:A704 admits both friendly and neutral cities. B849 is supplies only.
    anchors = [
        (0x1B, 0xA704, "JSR", "$DD79"), (0x1B, 0xA712, "CMP", "#$07"),
        (0x1B, 0xA714, "BEQ", "$A71B"), (0x1B, 0xA716, "CMP", "$6F03"),
        (0x1B, 0xA71E, "JSR", "$DC6B"), (0x1B, 0xA721, "CPX", "#$0A"),
        (0x1B, 0xA72B, "SBC", "$047C"), (0x1B, 0xA7A8, "LDA", "$0481,Y"),
        (0x1B, 0xA7B5, "CPX", "$0002"), (0x1B, 0xA7B8, "BNE", "$A806"),
        (0x1B, 0xA7BA, "LDA", "#$32"), (0x1B, 0xA804, "BNE", "$A811"),
        (0x1B, 0xA824, "JSR", "$D5BD"), (0x1B, 0xA830, "JSR", "$AD41"),
        (0x1B, 0xA85C, "JSR", "$DC6B"), (0x1B, 0xA863, "LDA", "#$07"),
        (0x1B, 0xA867, "STA", "($00),Y"), (0x1B, 0xA874, "STA", "($00),Y"),
        (0x1B, 0xAD55, "LDA", "$0481,X"), (0x1B, 0xAD88, "STA", "($00),Y"),
        (0x1B, 0xAD96, "STA", "($EE),Y"), (0x1B, 0xADE9, "STA", "($00),Y"),
        (0x1B, 0xB849, "JSR", "$DD79"), (0x1B, 0xB857, "CMP", "$6F03"),
        (0x1B, 0xB85A, "BNE", "$B864"), (0x1C, 0xDC6B, "LDY", "#$11"),
        (0x1C, 0xDC77, "CPY", "#$1B"), (0x1C, 0xDD8A, "LDA", "$9D72,Y"),
        # A final order can trigger AI discord against the new garrison.
        (0x0A, 0xBCCE, "LDA", "$0037"), (0x0A, 0xBCD1, "LDY", "#$03"),
        (0x0A, 0xBCD7, "SBC", "$0039"), (0x0A, 0xBCDE, "STA", "($22),Y"),
        (0x0A, 0xBD31, "LDA", "#$F9"), (0x0A, 0xBD33, "STA", "$6F8B"),
        (0x1A, 0xC861, "JMP", "$C97D"), (0x1A, 0xC99B, "LDA", "#$0F"),
        (0x1A, 0xCC54, "AND", "#$03"), (0x1A, 0xCC58, "LDA", "$0037"),
        (0x1A, 0xCC69, "INC", "$0402"), (0x1A, 0xCC81, "AND", "#$03"),
        (0x1A, 0xCC85, "JSR", "$CD6F"), (0x1A, 0xCD7E, "STA", "$6F8B"),
    ]
    for bank, pc, mnemonic, operand in anchors:
        if decode(prg, bank, pc)[1:] != (mnemonic, operand):
            raise ValueError(f"Unexpected transfer logic at {bank:02X}:{pc:04X}")
    cities = [block(prg, 0x10, 0x8C00 + 32 * i, 32) for i in range(30)]
    neutral = set()
    for source, city in enumerate(cities):
        if city[0] == 7:
            continue
        for target in block(prg, 0x10, 0x9D72 + 8 * source, 8):
            if target == 255:
                break
            if cities[target][0] == 7:
                neutral.add((source, target))
    if not {(2, 5), (11, 10)}.issubset(neutral):
        raise ValueError("Expected neutral routes missing")
    print(f"BWH_TRANSFER_OK instructions={len(anchors)} opening_neutral_routes={len(neutral)}")


def audit_roster(prg):
    # Compare the manual transcription against every 11:8DB4 record. Reused
    # glyphs must agree even when copied to another CHR page.
    for bank, pc, mnemonic, operand in [
        (0x17, 0xB1FD, "JSR", "$CFA3"), (0x17, 0xB208, "JSR", "$CFA3"),
        (0x18, 0xCFB3, "ADC", "$0002"), (0x18, 0xCFCD, "ADC", "$0002"),
        (0x18, 0xCFDB, "LDA", "#$B4"), (0x18, 0xCFE4, "LDA", "#$8D"),
        (0x18, 0xCFEE, "LDA", "($00),Y"),
        (0x1C, 0xDBB6, "LDA", "$0481"), (0x1C, 0xDBB9, "JSR", "$F2D7"),
        (0x1C, 0xDBBC, "LDY", "#$04"), (0x1C, 0xDBBE, "LDA", "($00),Y"),
        (0x1C, 0xDBCC, "LDY", "#$02"), (0x1C, 0xDBCE, "LDA", "($00),Y"),
        (0x19, 0xA7DD, "LDY", "#$11"), (0x19, 0xA7E3, "CMP", "#$FF"),
        (0x19, 0xA7F6, "LDY", "#$08"), (0x1F, 0xF36C, "LDA", "$F379,Y")
    ]:
        if decode(prg, bank, pc)[1:] != (mnemonic, operand):
            raise ValueError(f"Unexpected roster lookup at {bank:02X}:{pc:04X}")
    data = ROM.read_bytes()
    catalog = ROM.parents[1] / "src" / "BawangHD.Core" / "OfficerNames.txt"
    table = block(prg, 0x11, 0x8DB4, 237 * 13)
    if hashlib.sha256(table).hexdigest() != "7225573a9f59f80eab7e7084a048234b4debd07b2555d0f9e76356042f34e159":
        raise ValueError("Unexpected officer name table")
    lines = catalog.read_text(encoding="utf-8").splitlines()
    if len(lines) != 237:
        raise ValueError("Expected 237 officer names")
    glyphs = {}
    for i, line in enumerate(lines):
        page, *indices = officer_name(prg, i)
        indices = [tile for tile in indices if tile != 255]
        name = line[4:]
        if line[:4] != f"{i:03} " or len(name) != len(indices) or not 0x5F <= page <= 0x74:
            raise ValueError(f"Name length, page or ID mismatch at {i}")
        for tile, char in zip(indices, name):
            start = 16 + len(prg) + page * 1024 + tile * 16
            tiles = [data[start + k * 16:start + k * 16 + 16] for k in (0, 1, 16, 17)]
            bits = b"".join(tiles)
            # The bottom-left tile of 申 contains a single color-3 pixel.
            high = b"".join(t[8:] for t in tiles)
            expected = bytes(22) + b"\x80" + bytes(9) if (page, tile) == (0x6B, 0x2C) else bytes(32)
            if high != expected:
                raise ValueError(f"Unexpected second bitplane for {i}")
            if not any(bits) or glyphs.setdefault(bits, char) != char:
                raise ValueError(f"Inconsistent glyph for {i}: {char}")
    if len(glyphs) != 318:
        raise ValueError("Unexpected number of distinct officer glyphs")
    print(f"BWH_ROSTER_OK officers={len(lines)} glyphs={len(glyphs)}")


def city_name(prg, city, show=False):
    """1D:B0B3 indexes page number, six upper tiles, then six lower tiles."""
    if not 0 <= city < 30:
        raise ValueError("Expected city ID 0..29")
    record = block(prg, 0x1D, 0xB683 + 13 * city, 13)
    page = record[0]
    if page not in (0, *range(0x58, 0x5F)):
        raise ValueError(f"Unknown city name page for {city}")
    for pos in (1, 3, 5):
        pair = record[pos:pos+2]
        lower = record[pos+6:pos+8]
        if pos == 5 and pair == lower == bytes([1, 1]):
            continue
        if pair[0] not in (*range(0x24, 0x30, 2), 0x30) or pair[1] != pair[0]+1 or \
                lower != bytes([v + (16 if v < 0x30 else 2) for v in pair]):
            raise ValueError(f"Unexpected glyph layout for city {city}")
    if show:
        data = ROM.read_bytes()
        start = 16 + len(prg) + 1024 * page
        print(f"city {city} CHR {page:02X} tiles {record[1:].hex()}")
        for y in range(16):
            row = 1 + 6 * (y // 8)
            print("".join(" " if data[start + tile*16 + y%8] & (128 >> x) else "#"
                          for tile in record[row:row+6] if tile != 1 for x in range(8)))
    return record


def defense(prg):
    """Check deployment, incoming contact and player/CPU ordering in combat."""
    def word(bank, pc):
        return int.from_bytes(block(prg, bank, pc, 2), "little")

    if word(0x0C, 0xA02E + 2 * 10) != 0xC204 or [
        word(0x0D, 0xC20A + 2 * stage) for stage in (4, 5, 6)
    ] != [0xC2F7, 0xC30E, 0xC350]:
        raise ValueError("Deployment dispatch has changed")
    for bank, pc, mnemonic, operand in [
        (0x0C, 0xBFE7, "LDA", "$6F8D"), (0x0C, 0xBFEA, "STA", "$0509"),
        (0x0C, 0xBFED, "LDA", "$6F8C"), (0x0C, 0xBFF0, "STA", "$050A"),
        (0x0F, 0xCD59, "LDA", "$0087"), (0x0F, 0xCD61, "INC", "$0541"),
        (0x0F, 0xCD6B, "STA", "$04A8"), (0x0F, 0xCD6E, "STA", "$04A9"),
        (0x0F, 0xAD74, "LDA", "$0562"), (0x0F, 0xAD77, "BEQ", "$AD85"),
        (0x0F, 0xAD79, "LDA", "$0563"), (0x0F, 0xAD7C, "BEQ", "$ADAA"),
        (0x0F, 0xAD88, "STA", "$04AD"), (0x0F, 0xAD8E, "STA", "$04AE"),
        (0x0F, 0xADAA, "LDA", "$0560"), (0x0F, 0xADAD, "STA", "$04AE"),
        (0x0F, 0xADB0, "LDA", "$0561"), (0x0F, 0xADB3, "STA", "$04AD"),
        (0x0F, 0xADBF, "STA", "$04AC"), (0x0F, 0xADCB, "STA", "$04AB"),
        (0x0F, 0xB63E, "JSR", "$E87A"), (0x0F, 0xB641, "AND", "#$01"),
        (0x0F, 0xB647, "LDA", "#$0A"), (0x0F, 0xB649, "STA", "$0540"),
        (0x0F, 0xB6BA, "LDA", "$0541"), (0x0F, 0xB6F8, "AND", "#$01"),
        (0x0F, 0xB6FE, "STA", "$0540"), (0x0F, 0xB703, "STA", "$0541"),
        (0x17, 0xB165, "LDA", "$04AD,X"), (0x17, 0xB16F, "STA", "$04B1,X"),
        (0x17, 0xB391, "LDY", "$04AA"), (0x17, 0xB394, "LDA", "$04AB,Y"),
        (0x17, 0xB1FA, "LDA", "$04AD"), (0x17, 0xB1FD, "JSR", "$CFA3"),
        (0x17, 0xB205, "LDA", "$04AE"), (0x17, 0xB208, "JSR", "$CFA3"),
        (0x18, 0xCFDB, "LDA", "#$B4"), (0x18, 0xCFE4, "LDA", "#$8D"),
        (0x18, 0xC79C, "INC", "$04A9"), (0x18, 0xC8A4, "STA", "$04A8"),
        (0x18, 0xC5DE, "INC", "$04B8"), (0x18, 0xC5EA, "CMP", "#$05"),
        (0x18, 0xC5EE, "INC", "$04A9"), (0x18, 0xC66B, "LDA", "#$13"),
        (0x18, 0xC66D, "STA", "$04A8"),
        (0x18, 0xCC20, "INC", "$04A9"), (0x17, 0xB4E2, "JSR", "$D262"),
        (0x18, 0xD26E, "JSR", "$F368"), (0x18, 0xD27B, "CPX", "#$07"),
        (0x0D, 0xDD74, "LDA", "$0664"), (0x0D, 0xDD90, "LDA", "$066E"),
        (0x18, 0xC314, "LDA", "$04AE"), (0x18, 0xC317, "STA", "$0516"),
        (0x0E, 0xA307, "LDA", "$0561"), (0x0E, 0xA30D, "STA", "$0516"),
        (0x0E, 0xA32F, "LDA", "$0580"), (0x0E, 0xA332, "CMP", "#$FE"),
        (0x0E, 0xA341, "STA", "$0515"), (0x0E, 0xA351, "STA", "$0545"),
        (0x0E, 0xA366, "LDA", "$058B"), (0x0E, 0xA383, "STA", "$0517"),
        (0x0E, 0xA397, "STA", "$0545"),
        (0x0E, 0xA312, "STA", "$0517"), (0x0F, 0xB6CC, "INC", "$0541"),
        (0x0D, 0xDD97, "LDA", "$0632"), (0x0D, 0xDD9E, "STA", "$0514"),
        (0x0D, 0xDDA8, "JMP", "$DE14"), (0x0D, 0xDE2C, "JSR", "$DE82"),
        (0x0D, 0xDE52, "STA", "$6F44"), (0x0D, 0xDE67, "LDA", "#$53"),
        (0x0D, 0xDE31, "JMP", "$DE6D"), (0x0D, 0xDE70, "JSR", "$F368"),
        (0x0D, 0xDE77, "STA", "$042C"), (0x0D, 0xDE7D, "LDA", "#$55"),
        (0x0D, 0xDE7F, "JMP", "$F293"), (0x0D, 0xDE8E, "AND", "#$80"),
        (0x0C, 0xA436, "STA", "$0560,X"), (0x0C, 0xA442, "STA", "$052C,X"),
        (0x0C, 0xA449, "STA", "$052E,X"), (0x0D, 0xC6BC, "JSR", "$DF27"),
        (0x0D, 0xC6C6, "AND", "#$01"), (0x0D, 0xC6CA, "LDA", "$042D"),
        (0x0D, 0xC6D9, "LDA", "$0470"), (0x0D, 0xC6F5, "LDA", "$052E,Y"),
        (0x0D, 0xC6FA, "LDA", "$052C,Y"), (0x0D, 0xC70B, "LDA", "$6FA1,Y"),
        (0x0D, 0xC720, "AND", "#$F0"), (0x0D, 0xC72B, "SBC", "$11"),
        (0x0D, 0xC72D, "STA", "$042F"), (0x0D, 0xC744, "STA", "$0501"),
        (0x0D, 0xCBC8, "STA", "$051E"), (0x0D, 0xCC25, "STA", "$051F"),
        (0x0D, 0xDE87, "LDA", "$0628,Y"), (0x0D, 0xDE96, "CPY", "#$14"),
        (0x0D, 0xC163, "LDA", "$6F8C"), (0x0D, 0xC166, "STA", "$0509"),
        (0x0D, 0xC18E, "LDA", "$81"), (0x0D, 0xC190, "AND", "#$03"),
        (0x0D, 0xC19B, "LDA", "$6F8D"), (0x0D, 0xC19E, "STA", "$050B"),
        (0x0D, 0xC1A1, "JSR", "$BC2A"), (0x0C, 0xBC2A, "JSR", "$C91E"),
        (0x0D, 0xC926, "DEC", "$051E"), (0x0D, 0xC95A, "DEC", "$051F"),
        (0x0C, 0xBC48, "STA", "($00),Y"), (0x0C, 0xBC5B, "STA", "$0664,X"),
        (0x0C, 0xBBBB, "LDA", "$9D72,Y"), (0x0C, 0xBBDF, "STA", "$042C,Y"),
        (0x0D, 0xC086, "STA", "$0543"), (0x0D, 0xC09D, "JSR", "$B02B"),
        (0x0D, 0xC06B, "JSR", "$DF27"), (0x0D, 0xC06E, "BCC", "$C07C"),
        (0x0C, 0xA8BB, "JSR", "$EE07"), (0x08, 0xA01B, "JMP", "$D3EE"),
        (0x09, 0xD3FB, "LDA", "$0664,Y"), (0x09, 0xD4D7, "CMP", "#$3C"),
        (0x09, 0xD4DC, "CMP", "#$4B"), (0x09, 0xD4E1, "CMP", "#$55"),
        (0x09, 0xD4FD, "STA", "$0580,Y"), (0x09, 0xD505, "STY", "$0542"),
        (0x0C, 0xA953, "LDA", "$0580,Y"), (0x0C, 0xA95E, "CMP", "$ABC9,Y"),
        (0x0C, 0xAA06, "JSR", "$B860"), (0x0C, 0xAA09, "CMP", "#$06"),
        (0x0C, 0xAA0D, "JSR", "$AD80"), (0x0C, 0xAA8D, "LDA", "$ABC9,Y"),
        (0x0C, 0xAA9B, "JSR", "$B02B"), (0x0C, 0xADF1, "BEQ", "$ADF9"),
        (0x0C, 0xADF3, "CPY", "#$0A"), (0x0C, 0xB86A, "SBC", "#$01"),
        (0x0C, 0xB89C, "BCS", "$B8A0"), (0x0C, 0xB80F, "LDA", "$B85A,Y"),
        (0x0C, 0xB84B, "JSR", "$E87A"), (0x0C, 0xB854, "BCC", "$B858"),
        (0x0C, 0xB253, "JSR", "$E862"), (0x0C, 0xB257, "ADC", "#$0A"),
        (0x0C, 0xB289, "JSR", "$EAA5"), (0x0C, 0xB2AD, "JSR", "$EA7C"),
        (0x0C, 0xB243, "JSR", "$B7BE"), (0x0C, 0xB24D, "STA", "$0544"),
        (0x0C, 0xB264, "LDA", "$0522,Y"), (0x0C, 0xB2C6, "JSR", "$B6F0"),
        (0x0C, 0xB713, "STA", "$0522,Y"), (0x0C, 0xB71D, "STA", "$042C"),
        (0x0C, 0xBD21, "LDA", "#$0C"), (0x0D, 0xC9BA, "JSR", "$CA53"),
        (0x09, 0xCD7D, "LDA", "$0506"), (0x09, 0xCD80, "CMP", "#$1F"),
        (0x09, 0xCCBD, "LDA", "$0664,Y"), (0x09, 0xCCCF, "LDY", "#$08"),
        (0x09, 0xCCE0, "JSR", "$CC92"), (0x09, 0xCCFB, "CPY", "#$14"),
        (0x09, 0xCD48, "LDA", "#$04"), (0x09, 0xCD4D, "JSR", "$EBE9"),
        (0x09, 0xCD62, "LDA", "#$E8"), (0x09, 0xCD67, "LDA", "#$03"),
        (0x09, 0xCD6C, "JSR", "$EAA5"), (0x09, 0xCD75, "JMP", "$EBE9"),
        (0x09, 0xCD8C, "LDA", "#$01"), (0x09, 0xCD8E, "JSR", "$CD06"),
        (0x09, 0xCDA4, "BCC", "$CDB0"), (0x09, 0xCDB2, "STA", "$0524"),
        (0x09, 0xCDD3, "BCC", "$CDDF"), (0x09, 0xCDE7, "JMP", "$CF06"),
        (0x09, 0xCF06, "LDA", "$0664"), (0x09, 0xCF55, "LDA", "#$BF"),
        (0x09, 0xCD82, "BCC", "$CD8C"), (0x09, 0xCD89, "JMP", "$CEAB"),
        (0x09, 0xCDBD, "JMP", "$CEAB"), (0x09, 0xCEAB, "LDA", "$066E"),
        (0x09, 0xCEAE, "STA", "$052B"), (0x09, 0xCEB8, "JSR", "$CF92"),
        (0x09, 0xCECD, "LDA", "#$B5"), (0x09, 0xCF02, "STA", "$0514"),
        (0x0D, 0xCA0F, "INC", "$0501"), (0x0D, 0xCA51, "SEC", ""),
        (0x0D, 0xD2E4, "JSR", "$D0E1"), (0x0D, 0xD2F3, "JSR", "$D48D"),
        (0x0C, 0xA0C1, "JSR", "$DF27"), (0x0D, 0xDF27, "LDA", "$0304"),
        (0x0C, 0xA08D, "JSR", "$D5EE"), (0x0C, 0xA090, "LDA", "$0508"),
        (0x0C, 0xBEBA, "LDA", "$6F8B"), (0x0C, 0xBEBD, "CMP", "#$FF"),
        (0x0C, 0xBEFD, "INC", "$0501"), (0x0C, 0xBF01, "LDY", "$6F8F"),
        (0x0C, 0xBF04, "LDA", "$BF14,Y"), (0x0C, 0xBF07, "STA", "$0501"),
        (0x0C, 0xBF52, "STA", "$0600,Y"), (0x0C, 0xBF5B, "STA", "$0614,Y"),
        (0x0C, 0xBF87, "SBC", "$6F97"), (0x0C, 0xBF8F, "STA", "$0500"),
        (0x0C, 0xA51F, "LDA", "$6F8B"), (0x0C, 0xA535, "LDA", "$6F8B"),
        (0x0C, 0xBD33, "INC", "$0509"), (0x0C, 0xBD39, "CMP", "#$14"),
        (0x0D, 0xCD83, "BEQ", "$CD9C"), (0x0D, 0xCDAC, "JSR", "$F368"),
        (0x0D, 0xCDC3, "BEQ", "$CDE3"), (0x0D, 0xCDCC, "AND", "#$FC"),
        (0x0D, 0xCDD2, "LDA", "$050E"), (0x0D, 0xCDD5, "STA", "($00),Y"),
        (0x0D, 0xCDEA, "ORA", "#$03"), (0x0D, 0xCDEC, "STA", "($00),Y"),
        (0x0C, 0xA095, "LDA", "$007E"), (0x0C, 0xA09A, "INC", "$0501"),
        (0x0D, 0xDF2E, "LDA", "$0300"), (0x0C, 0xBD07, "STA", "$042C"),
        (0x0C, 0xA4C2, "LDA", "$0504"), (0x0C, 0xA4C7, "JSR", "$DB46"),
        (0x0C, 0xA4CA, "CMP", "#$05"), (0x0C, 0xA4CE, "LDY", "#$28"),
        (0x0C, 0xA4D0, "JSR", "$EE07"), (0x08, 0xA027, "JMP", "$D66E"),
        (0x09, 0xD670, "STA", "$0514"), (0x09, 0xD676, "STA", "$052B"),
        (0x09, 0xD6BD, "LDA", "#$51"), (0x09, 0xD6C4, "STA", "$0500"),
        (0x0C, 0xB9A1, "JSR", "$BB84"), (0x0C, 0xB9E1, "JSR", "$EDF5"),
        (0x0C, 0xBA04, "LDA", "$042C,Y"), (0x0C, 0xBA07, "STA", "$050B"),
        (0x0C, 0xBA0A, "JSR", "$BC11"), (0x0C, 0xBA72, "JSR", "$BC2A"),
        (0x0C, 0xBBFB, "STA", "$0550,Y"), (0x0C, 0xBC23, "CPY", "#$1B"),
        (0x0C, 0xBC74, "CMP", "#$07"), (0x0C, 0xBC90, "STA", "($00),Y"),
        (0x0D, 0xCD86, "LDA", "#$1E"), (0x0D, 0xCE30, "STA", "$0540"),
        (0x0D, 0xCE3A, "LDA", "$0550,Y"), (0x0D, 0xCF2D, "JSR", "$D1F9"),
        (0x0D, 0xCD2D, "JSR", "$D0E1"), (0x0D, 0xCD40, "LDA", "#$0F"),
        (0x0D, 0xCE67, "JSR", "$D0E1"), (0x0D, 0xCE6A, "STX", "$050A"),
        (0x0D, 0xCECC, "JSR", "$D167"), (0x0D, 0xCEF0, "BEQ", "$CF1A"),
        (0x0D, 0xCF18, "BEQ", "$CF33"), (0x0D, 0xCF30, "JMP", "$CD2A"),
        (0x0D, 0xD105, "LDA", "$0628,Y"), (0x0D, 0xD10C, "LDA", "$0664,Y"),
        (0x0D, 0xD11E, "LDA", "$6F47,Y"), (0x0D, 0xD1B2, "STA", "$0580,Y"),
        (0x0D, 0xD26C, "STA", "($00),Y"), (0x0D, 0xD296, "STA", "($00),Y"),
        (0x0D, 0xD299, "LDX", "#$00"), (0x0D, 0xD2C3, "STA", "$0664,X"),
        (0x0D, 0xD189, "LDA", "$0540"), (0x0D, 0xD196, "CMP", "$042C,Y"),
        (0x0D, 0xD1A6, "SBC", "$0550,Y"), (0x0D, 0xD202, "JSR", "$D20D"),
        (0x0D, 0xD21F, "AND", "#$FC"), (0x0D, 0xD231, "JSR", "$E856"),
        (0x1F, 0xE859, "AND", "#$07"), (0x0D, 0xD239, "LDA", "$9D72,Y"),
        (0x0D, 0xD243, "STA", "($00),Y"), (0x0D, 0xD255, "JSR", "$BC11"),
        (0x0D, 0xCD7A, "JSR", "$BB84"), (0x0D, 0xCD83, "BEQ", "$CD9C"),
        (0x0D, 0xCD77, "STA", "$0504"), (0x0D, 0xCD8C, "LDA", "$0550,Y"),
        (0x0D, 0xCD8F, "CMP", "#$0A"), (0x0D, 0xCD91, "BCS", "$CD99"),
        (0x0D, 0xCD9A, "BPL", "$CD8C"), (0x0D, 0xD261, "CMP", "$052B"),
        (0x0D, 0xD269, "STX", "$052C"), (0x09, 0xC041, "LDA", "$052B"),
        (0x09, 0xC06F, "LDA", "$052C"), (0x09, 0xC07F, "ADC", "$0526,X"),
        (0x09, 0xC096, "ADC", "$0522,X"),
        (0x19, 0xA00C, "JMP", "$AD81"), (0x19, 0xBE60, "CPX", "#$1E"),
        (0x0D, 0xDDCF, "JSR", "$DE82"), (0x0D, 0xDDD7, "STY", "$0509"),
        (0x0D, 0xDDF1, "LDA", "#$54"), (0x0D, 0xDDF3, "STA", "$050A"),
        (0x19, 0xBE52, "CMP", "$040A"), (0x19, 0xBE5D, "BNE", "$BE70"),
        (0x19, 0xBE75, "STA", "$6F3F"), (0x19, 0xBE7A, "STA", "$6F41"),
        (0x19, 0xBE83, "JSR", "$C67C"), (0x19, 0xBE9B, "JSR", "$C708"),
        (0x1A, 0xC6C4, "ADC", "#$08"), (0x1A, 0xC6EE, "ADC", "#$08"),
        (0x1A, 0xC71F, "SBC", "$C737,Y"), (0x1A, 0xC72A, "SBC", "$C755,Y"),
        (0x19, 0xBEA2, "STY", "$040C"), (0x19, 0xBEAF, "CMP", "$040A"),
        (0x19, 0xBEF4, "DEC", "$0402"), (0x19, 0xBF19, "LDA", "$0481"),
        (0x19, 0xBF1F, "STA", "$040D"), (0x19, 0xBF7C, "DEC", "$0402"),
        (0x19, 0xBF90, "LDA", "$040D"), (0x19, 0xBF98, "STA", "($00),Y"),
        (0x19, 0xBFA1, "JSR", "$C101"), (0x19, 0xBFA4, "INC", "$0402"),
        (0x1A, 0xC101, "LDA", "$040C"), (0x1A, 0xC107, "LDA", "$040D"),
        (0x1A, 0xC11E, "LDY", "#$11"), (0x1A, 0xC128, "STA", "($00),Y"),
        (0x1A, 0xC12F, "STA", "($00),Y"),
        (0x19, 0xBE64, "LDA", "$0471"), (0x1A, 0xC397, "JSR", "$F368"),
        (0x1A, 0xC3A1, "LDA", "#$FF"), (0x1A, 0xC3A3, "STA", "($00),Y"),
    ]:
        if decode(prg, bank, pc)[1:] != (mnemonic, operand):
            raise ValueError(f"Combat instruction mismatch at {bank:02X}:{pc:04X}")
    for pc, mnemonic, operand in [
        (0xC30E, "INC", "$050A"), (0xC32B, "LDA", "$0664,Y"),
        (0xC34C, "JSR", "$C3CB"), (0xC3AB, "JSR", "$C4B1"),
        (0xC3C7, "INC", "$0509"), (0xC3E6, "LDA", "$8C52,Y"),
        (0xC403, "JSR", "$D6B6"), (0xC45F, "LDA", "$94D6,Y"),
        (0xC41C, "JSR", "$DE9E"), (0xC435, "LDA", "$8000,Y"),
        (0xC163, "LDA", "$6F8C"), (0xC16D, "STA", "$042C"),
        (0xC170, "INC", "$0501"), (0xC19B, "LDA", "$6F8D"), (0xC1A1, "JSR", "$BC2A"),
        (0xC48E, "JSR", "$DE9E"), (0xC49F, "LDA", "$932E,Y"),
        (0xC4F6, "CMP", "#$1F"), (0xC570, "CMP", "#$14"),
        (0xC531, "CMP", "#$0F"), (0xC574, "CMP", "#$0F"),
        (0xDEAA, "LDA", "$9D72,Y"), (0xDEB8, "LDA", "$9E62,Y"),
        (0xC4D6, "JSR", "$C447"), (0xDECB, "LDA", "$9D72,Y"),
        (0xDEE2, "LDA", "$9AB4,Y")
    ]:
        if decode(prg, 0x0D, pc)[1:] != (mnemonic, operand):
            raise ValueError(f"Defense instruction mismatch at 0D:{pc:04X}")
    if [word(0x1F, 0xF379 + 2 * i) for i in range(7)] != [0x6F07 + 8 * i for i in range(7)]:
        raise ValueError("Unexpected ruler addresses in surrender check")
    if block(prg, 0x0C, 0xBFAA, 6) != bytes.fromhex("CE 05 05 CE 05 05"):
        raise ValueError("Enemy melee cost changed")
    if word(0x0C, 0xB042 + 2 * 5) != 0xB243 or word(0x0C, 0xBE84 + 2 * 14) != 0xC178:
        raise ValueError("Enemy fire arrow or withdrawal dispatch changed")
    if ([word(0x0C, 0xBE84 + 2 * i) for i in range(5)] != [0xBEA6, 0xBEBA, 0xBF01, 0xBF19, 0xBF7C] or
            block(prg, 0x0C, 0xBF14, 5) != bytes.fromhex("03 05 08 0C 0D") or
            [word(0x0C, 0xA462 + 2 * i) for i in (2, 3, 4)] != [0xA4B5, 0xA51F, 0xA535] or
            word(0x0C, 0xBCA3 + 2 * 4) != 0xBD2C):
        raise ValueError("Unexpected enemy movement dispatch")
    if (word(0x0C, 0xA8BE) != 0xA01B or word(0x0C, 0xADAC + 2 * 5) != 0xADEE or
            block(prg, 0x0C, 0xABC9 + 5, 1) != bytes([8]) or
            block(prg, 0x0C, 0xB85A, 6) != bytes.fromhex("0F 0A 05 00 FB F6")):
        raise ValueError("Fire arrow cost, distance or target check changed")
    for index, count in enumerate((2, 4, 6, 8, 10, 12, 14, 15, 16)):
        start = word(0x09, 0xD509 + 2 * index)
        if block(prg, 0x09, start, count + 1) != bytes(range(count)) + b"\xff":
            raise ValueError(f"Unexpected tactic list {index}")
    if word(0x0C, 0xA4D3) != 0xA027:
        raise ValueError("Fort capture dispatch changed")
    for officer, expected in {
        51: (0x69, 6, 8, 255), 117: (0x66, 34, 36, 255),
        167: (0x71, 42, 46, 255), 174: (0x65, 2, 10, 255),
    }.items():
        if officer_name(prg, officer) != expected:
            raise ValueError(f"Unexpected name for officer {officer}")
    layouts = {}
    routes = {}
    for city in range(30):
        neighbors = block(prg, 0x10, 0x9D72 + city * 8, 8)
        choices = block(prg, 0x11, 0x9AB4 + city * 8, 8)
        for attacker, index in zip(neighbors, choices):
            if attacker == index == 255:
                break
            if attacker >= 30 or attacker == city or index not in (0, 1):
                raise ValueError(f"Invalid route to {city}")
            routes[attacker, city] = index
            start = word(6, 0x8C52 + city * 2) + 32 * index
            limit = word(6, 0x94D6 + city * 2) + 4 * index
            raw = block(prg, 6, start, 32)
            # Both tables store Y before X. The placement scan only tests occupancy.
            positions = list(zip(raw[1::2], raw[::2]))
            y0, x0, y1, x1 = block(prg, 6, limit, 4)
            layouts[city, index] = positions, (x0, y0, x1, y1)
    if len(routes) != 128 or len(layouts) != 53 or any((b,a) not in routes for a,b in routes):
        raise ValueError("Unexpected route or layout count")
    for (city, index), (positions, (x0, y0, x1, y1)) in layouts.items():
        outside = [p for p in positions if not (x0 <= p[0] < x1 and y0 <= p[1] < y1)]
        if outside or len(set(positions)) < len(positions):
            print(f"city={city} layout={index} outside={outside} distinct={len(set(positions))}")
    points, bounds = layouts[2, routes[4, 2]]
    if points[:3] != [(21, 9), (25, 10), (24, 8)] or bounds != (17, 5, 26, 14):
        raise ValueError("Bingzhou deployment differs from the replay")
    print(f"4 -> 2: first three {points[:3]}, movement bounds [min,max) {bounds}")
    print(f"BWH_DEFENSE_TABLES_OK routes={len(routes)} layouts={len(layouts)}")


def audit(prg):
    recruitment = [
        (0x19,0xB9CE,"LDA","$BA50,Y"), (0x19,0xB9D8,"CPY","#$24"),
        (0x19,0xB9E1,"STA","$0473"), (0x19,0xB9E6,"STA","$0470"),
        (0x1B,0xA95C,"CMP","#$63"), (0x1B,0xA9BD,"JSR","$DDDC"),
        (0x1B,0xA9EE,"JSR","$DDDC"), (0x1C,0xDDDF,"SBC","#$10"),
        (0x1C,0xDDE4,"SBC","#$27"), (0x1C,0xDDED,"LDA","#$0F"),
        (0x1B,0xAB6F,"LDX","#$02"), (0x1B,0xAB75,"CMP","$0473"),
        (0x1B,0xAB7A,"LDX","#$0D"), (0x1B,0xAB7F,"JSR","$E85C"),
        (0x1B,0xAB85,"BCC","$AB8A"), (0x1B,0xAB87,"JMP","$ACE0"),
        (0x1B,0xAB9F,"LDA","#$3A"), (0x1B,0xAD3C,"LDA","#$39"),
        (0x1F,0xF26D,"STA","$0311"), (0x1F,0xE85F,"AND","#$0F")
    ]
    for bank, pc, opcode, operand in recruitment:
        if decode(prg, bank, pc)[1:] != (opcode, operand):
            raise ValueError(f"Search result logic changed at {bank:02X}:{pc:04X}")
    print(f"BWH_SEARCH_RESULTS_OK instructions={len(recruitment)}")
    for pc, op, operand in [
        (0xAC5C, "LDA", "#$83"), (0xAC61, "LDA", "#$B6"),
        (0xB0B3, "LDA", "$0402"), (0xB0B8, "ADC", "$0402"),
        (0xB0C1, "ADC", "$0402"), (0xB0D3, "ADC", "$0152"),
        (0xB0DC, "ADC", "$0153"), (0xB0FA, "STA", "$016F,X"),
        (0xB107, "STA", "$017D,X"), (0xB10C, "CPY", "#$0D"),
    ]:
        if decode(prg, 0x1D, pc)[1:] != (op, operand):
            raise ValueError(f"City label dispatch mismatch at 1D:{pc:04X}")
    if len({city_name(prg, city) for city in range(30)}) != 30:
        raise ValueError("Duplicate city names")
    # Keep the expected old replay observations separate from the native table addresses.
    anchors = [
        (0x1E, 0xDDD7, "LDA", "#$8C"), (0x1E, 0xDE0E, "CPX", "#$C0"),
        (0x1E, 0xDE1C, "LDA", "#$80"), (0x1E, 0xDE53, "CPX", "#$40"),
        (0x1F, 0xF2D1, "ADC", "#$60"), (0x1F, 0xF302, "ADC", "#$63"),
        (0x19, 0xA291, "CMP", "#$ED"), (0x19, 0xA075, "LDA", "$A104,Y"),
        (0x19, 0xA0B0, "LDA", "$A0E4,Y"), (0x19, 0xBAC3, "LDA", "$BADF,Y"),
        (0x1C, 0xDF28, "LDA", "$DEE9,Y"), (0x1C, 0xDF2E, "LDA", "$DF07,Y"),
        (0x1B, 0xA4D1, "JSR", "$E850"), (0x1B, 0xA5F2, "SBC", "$0472"),
        (0x1B, 0xB2C6, "LDA", "#$14"), (0x1B, 0xB390, "LDA", "#$14"),
        (0x1B, 0xB3B5, "LDA", "#$64"), (0x19, 0xAB8F, "JSR", "$E862"),
        (0x19, 0xABDC, "JSR", "$E850"), (0x19, 0xAC68, "JSR", "$A1C2"),
        (0x19, 0xACAB, "JSR", "$A1C2"), (0x19, 0xA870, "JSR", "$A1C2"),
        (0x19, 0xAAEF, "JSR", "$A1C2"), (0x0A, 0x8887, "STA", "$0507"),
    ]
    for bank, pc, name, arg in anchors:
        if decode(prg, bank, pc)[1:] != (name, arg):
            raise ValueError(f"Audit instruction mismatch at {bank:02X}:{pc:04X}")
    cities = [block(prg, 0x10, 0x8C00 + i * 32, 32) for i in range(30)]
    officers = [block(prg, 0x11, 0x8000 + i * 12, 12) for i in range(237)]
    x = block(prg, 0x1C, 0xDEE9, 30)
    y = block(prg, 0x1C, 0xDF07, 30)
    if len(set(zip(x, y))) != 30 or sum(c[0] == 7 for c in cities) != 11:
        raise ValueError("Opening map mismatch")
    prices = block(prg, 0x19, 0xBADF, 9)
    if list(prices) != list(range(10, 27, 2)):
        raise ValueError("Domestic cost table mismatch")
    print("founder faction cities health force intellect virtue troops")
    for officer, faction, count in [(222,4,1),(131,2,2),(138,3,4),(8,1,3),(182,6,3),(220,5,4),(173,0,2)]:
        owned = [c for c in cities if c[0] == faction]
        if len(owned) != count or sum(c[17] == officer for c in owned) != 1:
            raise ValueError(f"Founder {officer} territory mismatch")
        row = officers[officer]
        print(officer, faction, count, *row[:3], row[4], int.from_bytes(row[8:10], "little"))
    print(f"BWH_ROM_AUDIT_OK instructions={len(anchors)} cities={len(cities)} officers={len(officers)}")


def check(prg):
    anchors = [
        (0x1F, 0xE880, "LDA", "$E8BA,X"), (0x1F, 0xE883, "INC", "$0050"),
        (0x1F, 0xF8A1, "INC", "$50"), (0x1F, 0xE856, "JSR", "$E87A"),
        (0x1C, 0xDBEB, "LDA", "$DC23,Y"), (0x1C, 0xDC76, "INY", ""),
        (0x1B, 0xA90F, "JSR", "$DB99"), (0x1B, 0xAA66, "CPY", "#$03"),
        (0x1B, 0xAA75, "JSR", "$EA7C"), (0x1B, 0xAB54, "SBC", "$042C"),
        (0x19, 0xA01B, "JMP", "$B964"), (0x19, 0xB977, "LDA", "#$14"),
        (0x1C, 0xC20A, "LDY", "#$30"), (0x1C, 0xC284, "JSR", "$EBE9"),
        (0x1C, 0xC317, "JSR", "$DB72"), (0x1C, 0xC3F4, "JSR", "$DB72"),
        (0x1C, 0xDB84, "JMP", "$EAA5"), (0x1C, 0xC379, "JSR", "$DDDC"),
    ]
    for bank, pc, mnemonic, operand in anchors:
        if decode(prg, bank, pc)[1:] != (mnemonic, operand):
            raise ValueError(f"Instruction mismatch at {bank:02X}:{pc:04X}")
    random_table = block(prg, 0x1F, 0xE8BA, 256)
    if len(set(random_table)) != 256:
        raise ValueError("Random table layout changed")
    buy, sell = price(prg, 2)
    if (buy, sell, price(prg, 12)) != (86, 75, (97, 86)):
        raise ValueError("Unexpected city rates")
    if [(q * 100 // buy, q * sell // 100) for q in (1, 10, 100)] != [(1, 0), (11, 7), (116, 75)]:
        raise ValueError("Market replay mismatch")
    for city, first in [(4, 68), (11, 99), (20, 233), (26, 168)]:
        if next(candidates(prg, city)) != (first, 189):
            raise ValueError(f"Unexpected first candidate in city {city}")
    print(f"BWH_ROM_RULES_OK instructions={len(anchors)} random_entries={len(random_table)}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--code", nargs=3, metavar=("BANK", "START", "END"), type=lambda s: int(s, 16))
    parser.add_argument("--cities", action="store_true", help="show rates and scheduled candidates, not current availability")
    parser.add_argument("--search", action="store_true", help="show initial result slots before eligibility checks")
    parser.add_argument("--turns", action="store_true", help="show faction sequences and starting orders by city count")
    parser.add_argument("--defense", action="store_true", help="audit deployment, incoming attacks, duels and commanders")
    parser.add_argument("--roster", action="store_true", help="compare roster IDs and repeated glyphs with the local ROM")
    parser.add_argument("--transfer", action="store_true", help="check relocation, evacuation and supply route conditions")
    parser.add_argument("--campaign-code", action="store_true", help="read opening, calendar, scout, governor and battle branches without playing")
    parser.add_argument("--armory", action="store_true", help="check shops, equipment, price and battle lookups")
    parser.add_argument("--facilities", action="store_true", help="check city facilities, sales, tuition and healing")
    parser.add_argument("--rewards", action="store_true", help="check officer rewards, city relief and random draws")
    parser.add_argument("--names", nargs="+", type=int, help="inspect local name glyphs by decimal officer ID")
    parser.add_argument("--city-names", nargs="+", type=int, help="inspect local city labels by decimal city ID")
    parser.add_argument("--audit", action="store_true", help="check opening records and previously observed rules")
    args = parser.parse_args()
    try:
        prg = read_prg()
        check(prg)
        if args.code:
            listing(prg, *args.code)
        if args.turns:
            turns(prg)
        if args.defense:
            defense(prg)
        if args.roster:
            audit_roster(prg)
        if args.transfer:
            audit_transfer(prg)
        if args.campaign_code:
            audit_campaign(prg)
            audit_endings(prg)
            audit_alliance(prg)
            audit_schemes(prg)
            audit_missions(prg)
            audit_tactics(prg)
            audit_duel(prg)
            audit_spoils(prg)
            audit_garrison(prg)
            audit_villages(prg)
            audit_disasters(prg)
            audit_personnel(prg)
            audit_income(prg)
        if args.armory:
            audit_armory(prg)
        if args.facilities:
            audit_facilities(prg)
        if args.rewards:
            audit_rewards(prg)
        for officer in args.names or []:
            officer_name(prg, officer, show=True)
        for city in args.city_names or []:
            city_name(prg, city, show=True)
        if args.audit:
            audit(prg)
    except (OSError, ValueError) as error:
        parser.error(str(error))
    if args.cities:
        print("city  buy_rice_per_100_gold  sell_gold_per_100_rice  scheduled_officer@year")
        for city in range(30):
            buy, sell = price(prg, city)
            people = " ".join(f"{i}@{y}" for i, y in candidates(prg, city))
            print(f"{city:02} {buy:5} {sell:5}  {people}")
    if args.search:
        for row in range(9):
            print(f"row {row}:", *block(prg, 0x1C, 0xDC23 + 8 * row, 8))


if __name__ == "__main__":
    main()
