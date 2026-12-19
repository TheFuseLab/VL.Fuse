"""Report library Cache regions with a literal true Force pin as CSV on stdout.

The scope matches the Library category in VLTests. A forced region runs whenever
its parent evaluates. Use the report to select runtime probes, not as a list of
regions whose Force link can safely be deleted.
"""
import csv
import sys
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def choice(node):
    choices = node.findall("{property}NodeReference/Choice")
    return choices[-1].get("Name") if choices else None


def audit(path, counts):
    doc = ET.parse(path)
    parent = {child: node for node in doc.iter() for child in node}
    elements = {e.get("Id"): e for e in doc.iter() if e.get("Id")}
    incoming = defaultdict(list)
    for link in doc.iter("Link"):
        ids = link.attrib["Ids"].split(",")
        incoming[ids[-1]].append(ids[0])

    def label(source_id):
        element = elements[source_id]
        owner = parent[element]
        return ".".join(part for part in (choice(owner), element.get("Name") or element.tag) if part)

    for cache in doc.iter("Node"):
        if choice(cache) != "Cache":
            continue
        pin = cache.find("Pin[@Name='Force']")
        source = pin
        visited = set()
        # A join, operation input or slot may change. Only follow plain routing points.
        while source is not None:
            if source in visited:
                source = None
                break
            visited.add(source)
            links = incoming.get(source.attrib["Id"], [])
            if not links:
                break
            if len(links) != 1 or (source is not pin and source.tag != "ControlPoint"):
                source = None
                break
            source = elements.get(links[0])

        if source is pin and pin is not None:
            trigger = "default" if pin.get("DefaultValue", "").lower() == "true" else "off"
        elif source is not None and source.tag == "Pad" and "SlotId" not in source.attrib:
            trigger = {"true": "pad", "false": "off"}.get(source.get("Value", "").lower(), "other")
        else:
            trigger = "other"
        counts[trigger] += 1
        if trigger not in ("pad", "default"):
            continue

        owner = parent[cache]
        while owner in parent and not (owner.tag == "Node" and owner.get("Name")):
            owner = parent[owner]
        borders = {p.attrib["Id"] for p in cache.findall("ControlPoint[@Alignment='Top']")}
        inside = {e.attrib["Id"] for e in cache.iter() if "Id" in e.attrib}
        bypass = [src for dest in inside - borders - {pin.attrib["Id"]}
                  for src in incoming.get(dest, []) if src not in inside]
        operations = sorted({choice(n) for n in cache.iter("Node")
                             if n.find("{property}NodeReference[@LastDependency='Fuse.dll']"
                                       "/Choice[@Kind='OperationCallFlag']") is not None})
        yield (path.relative_to(ROOT).as_posix(), owner.get("Name"), cache.attrib["Id"], trigger,
               len(borders), len(bypass), " | ".join(sorted(map(label, bypass))),
               len(cache.findall(".//Pad[@SlotId]")),
               " | ".join(operations))


if __name__ == "__main__":
    files = sorted([*ROOT.glob("*.vl"), *(ROOT / "vl").rglob("*.vl")])
    counts = Counter()
    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow(["file", "process", "cache", "trigger", "top_inputs", "bypass_links", "bypass_sources",
                     "slot_pads", "fuse_operations"])
    for file in files:
        writer.writerows(audit(file, counts))
    print(f"{len(files)} documents, {sum(counts.values())} caches, "
          f"{counts['pad']} true pads, {counts['default']} true defaults, "
          f"{counts['off']} off, {counts['other']} other", file=sys.stderr)
