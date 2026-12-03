"""Public C# symbols declared under src/, read from source."""
from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
import re

LITERAL_OR_COMMENT = re.compile(
    r'(?P<comment>/\*.*?\*/|//[^\n]*)'
    r'|(?P<string>\$*"""(?:.|\n)*?"""|\$?@\$?"(?:""|[^"])*"|\$?"(?:\\.|[^"\\\n])*"'
    r"|'(?:\\.|[^'\\\n])')",
    re.S)
DIRECTIVE = re.compile(r"^\s*#[^\n]*", re.M)
ATTRIBUTES = re.compile(r"^(?:\s*\[[^\[\]]*(?:\[[^\[\]]*\][^\[\]]*)*\])+")
TYPE_DECLARATION = re.compile(
    r"^(?P<modifiers>(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|ref|unsafe|file|new)\s+)*)"
    r"(?P<kind>class|interface|struct|enum|record(?:\s+(?:class|struct))?|delegate\s+[\w<>\[\]?,.\s]+?)\s+"
    r"(?P<name>@?\w+)\s*(?P<generics><[^>]*>)?")
MODIFIERS = re.compile(r"^(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|virtual|override|"
                       r"async|extern|unsafe|new|const|volatile|event|required|implicit|explicit|ref)\s+)*")
IDENTIFIER = re.compile(r"@?\w+")
TRAILING_IDENTIFIER = re.compile(r"(?:^|\s)(@?\w+)$")


def without_literals_and_comments(text: str) -> str:
    text = LITERAL_OR_COMMENT.sub(lambda match: " " if match.group("comment") else '""', text)
    return DIRECTIVE.sub("", text)


def strip_attributes(declaration: str) -> str:
    return ATTRIBUTES.sub("", declaration).strip()


def top_level_split(text: str) -> list[str]:
    parts, depth, current = [], 0, ""
    for char in text:
        depth += {"(": 1, "<": 1, "[": 1, ")": -1, ">": -1, "]": -1}.get(char, 0)
        if char == "," and depth == 0:
            parts.append(current)
            current = ""
        else:
            current += char
    return parts + [current] if current.strip() else parts


def parenthesized(text: str) -> str:
    start, depth = text.index("("), 0
    for index in range(start, len(text)):
        depth += {"(": 1, ")": -1}.get(text[index], 0)
        if depth == 0:
            return text[start + 1:index]
    return text[start + 1:]


def last_identifier(declaration: str) -> str | None:
    words = IDENTIFIER.findall(strip_attributes(declaration).split("=", 1)[0])
    return words[-1].lstrip("@") if words else None


def without_trailing_generics(text: str) -> str:
    text = text.rstrip()
    depth = 0
    for index in range(len(text) - 1, -1, -1) if text.endswith(">") else ():
        depth += {">": 1, "<": -1}.get(text[index], 0)
        if depth == 0:
            return text[:index].rstrip()
    return text


def method_name(body: str) -> str | None:
    for index, char in enumerate(body):
        if char == "=":
            return None
        name = TRAILING_IDENTIFIER.search(without_trailing_generics(body[:index])) if char == "(" else None
        if name is not None:
            return name.group(1)
    return None


def member_names(declaration: str) -> list[str]:
    if "operator" in declaration.split() or re.search(r"\bthis\s*\[", declaration):
        return []
    body = MODIFIERS.sub("", declaration)
    if (name := method_name(body)) is not None:
        return [name.lstrip("@")]
    first, *others = top_level_split(re.split(r"=>", body, maxsplit=1)[0])
    words = first.split("=", 1)[0].split()
    names = [words[-1] if len(words) > 1 else ""] + [other.split("=", 1)[0].strip() for other in others]
    return [name.lstrip("@") for name in names if IDENTIFIER.fullmatch(name)]


@dataclass
class Scope:
    kind: str
    symbol: str = ""
    visible: bool = False
    type_kind: str = ""


class SymbolReader:
    """Walks one file's declarations by brace scope and records public names."""

    def __init__(self, location: str) -> None:
        self.location = location
        self.symbols: dict[str, str] = {}
        self.namespace = ""
        self.scopes: list[Scope] = []

    def read(self, text: str) -> dict[str, str]:
        pending = ""
        for char in without_literals_and_comments(text):
            if char in "{};":
                self.close(strip_attributes(" ".join(pending.split())), char)
                pending = ""
            else:
                pending += char
        return self.symbols

    def close(self, declaration: str, delimiter: str) -> None:
        parent = self.scopes[-1] if self.scopes else None
        if delimiter == "}":
            self.end_scope(declaration, parent)
        elif declaration.startswith("namespace "):
            self.enter_namespace(declaration.split()[1], delimiter)
        elif not self.declare_type(declaration, parent, delimiter):
            self.declare_member(declaration, parent)
            if delimiter == "{":
                self.scopes.append(Scope("body"))

    def add(self, symbol: str) -> None:
        self.symbols.setdefault(symbol, self.location)

    def end_scope(self, declaration: str, scope: Scope | None) -> None:
        if scope is not None and scope.type_kind == "enum" and scope.visible:
            for member in top_level_split(declaration):
                if (name := last_identifier(member.split("=", 1)[0])) is not None:
                    self.add(f"{scope.symbol}.{name}")
        if self.scopes:
            self.scopes.pop()

    def enter_namespace(self, name: str, delimiter: str) -> None:
        if delimiter == ";":
            self.namespace = name
        else:
            self.scopes.append(Scope("namespace", name))

    def enclosing_name(self, parent: Scope | None) -> str:
        if parent is not None and parent.kind == "type":
            return parent.symbol
        namespaces = [scope.symbol for scope in self.scopes if scope.kind == "namespace"]
        return namespaces[-1] if namespaces else self.namespace

    def declare_type(self, declaration: str, parent: Scope | None, delimiter: str) -> bool:
        match = TYPE_DECLARATION.match(declaration)
        if match is None or (parent is not None and parent.kind == "body"):
            return False
        outer_visible = parent is None or parent.kind == "namespace" or parent.visible
        visible = outer_visible and self.visible_modifiers(set(match.group("modifiers").split()), parent)
        generics = re.sub(r"\s+", " ", match.group("generics") or "").replace(" ,", ",")
        prefix = self.enclosing_name(parent)
        name = match.group("name").lstrip("@") + generics
        symbol = f"{prefix}.{name}" if prefix else name
        kind = match.group("kind").split()[0]
        if visible:
            self.add(symbol)
            self.declare_positional_properties(symbol, kind, declaration[match.end():])
        if delimiter == "{":
            self.scopes.append(Scope("type", symbol, visible, kind) if kind != "delegate" else Scope("body"))
        return True

    def declare_positional_properties(self, symbol: str, kind: str, remainder: str) -> None:
        if kind == "record" and remainder.lstrip().startswith("("):
            for parameter in top_level_split(parenthesized(remainder)):
                if (name := last_identifier(parameter)) is not None:
                    self.add(f"{symbol}.{name}")

    def declare_member(self, declaration: str, parent: Scope | None) -> None:
        if not declaration or parent is None or parent.kind != "type" or not parent.visible or parent.type_kind == "enum":
            return
        if self.visible_modifiers(set(MODIFIERS.match(declaration).group(0).split()), parent):
            for name in member_names(declaration):
                self.add(f"{parent.symbol}.{name}")

    @staticmethod
    def visible_modifiers(modifiers: set[str], parent: Scope | None) -> bool:
        if parent is None or parent.kind != "type":
            return "public" in modifiers
        if parent.type_kind == "interface":
            return "private" not in modifiers
        return "public" in modifiers or ("protected" in modifiers and "private" not in modifiers)


def public_symbols(root: Path) -> dict[str, str]:
    """Maps each public type and member name under src/ to the file that declares it."""
    symbols: dict[str, str] = {}
    for path in sorted(root.glob("src/**/*.cs")):
        if "bin" in path.parts or "obj" in path.parts:
            continue
        reader = SymbolReader(path.relative_to(root).as_posix())
        for symbol, location in reader.read(path.read_text(encoding="utf-8")).items():
            symbols.setdefault(symbol, location)
    return symbols
