from __future__ import annotations

from pathlib import Path
import re
import unittest


ROOT = Path(__file__).resolve().parents[2]
PAGE_WALKER = "LinkPager.cs"
LOOP_START = re.compile(r"^(?P<indent>[ ]*)(?:while|for)[ ]*\((?!.*;$)|^(?P<do_indent>[ ]*)do[ ]*$", re.MULTILINE)
NEXT_PAGE = re.compile(r"[nN]ext(?:Page|Cursor|Start|Link|Token)|[pP]age(?:Number|Index|Token)|HasMoreResults|ResultOffset = (?!null)|StartIndex =")
COMMENT = re.compile(r"//.*")
PRIVATE_PAGE_LIMIT = re.compile(r"(?:private|internal) const int \w*(?:Max\w*Pages|PageLimit)\w*")


def paging_loops(source: str) -> list[int]:
    lines = []
    source = COMMENT.sub("", source)
    for loop in LOOP_START.finditer(source):
        indent = loop["indent"] if loop["indent"] is not None else loop["do_indent"]
        end = re.compile(rf"^{indent}}}.*(?:\n{indent}while.*)?", re.MULTILINE).search(source, loop.end())
        body = source[loop.start(): end.end() if end else len(source)]
        if NEXT_PAGE.search(body):
            lines.append(source.count("\n", 0, loop.start()) + 1)
    return lines


class PagingLoopTests(unittest.TestCase):
    def test_only_the_page_walker_reads_pages_in_a_loop(self) -> None:
        found = [
            f"{path.relative_to(ROOT)}:{line}"
            for path in sorted((ROOT / "src").glob("**/*.cs"))
            if path.name != PAGE_WALKER and "obj" not in path.parts
            for line in paging_loops(path.read_text(encoding="utf-8"))
        ]
        self.assertEqual([], found, "Read pages with LinkPager, which returns every row or throws.")

    def test_no_client_has_a_page_limit_of_its_own(self) -> None:
        found = [
            f"{path.relative_to(ROOT)}: {limit.group()}"
            for path in sorted((ROOT / "src").glob("**/*.cs"))
            if "obj" not in path.parts
            for limit in PRIVATE_PAGE_LIMIT.finditer(path.read_text(encoding="utf-8"))
        ]
        self.assertEqual([], found, "Let the caller set MaxPages, and report HasMoreResults when it ends the read.")

    def test_each_kind_of_loop_is_found(self) -> None:
        for loop in (
            "    while (true)\n    {\n        cursor = page.NextCursor;\n    }\n",
            "    do\n    {\n        page = Read();\n    }\n    while (page.NextPageToken is not null);\n",
            "    for (var n = 1; ; n++)\n    {\n        query = query with { ResultOffset = n };\n    }\n",
        ):
            self.assertEqual([1], paging_loops(loop), loop)

    def test_other_loops_are_allowed(self) -> None:
        self.assertEqual([], paging_loops("    while (reader.Read())\n    {\n        count++;\n    }\n\n    var next = page.NextCursor;\n"))


if __name__ == "__main__":
    unittest.main()
