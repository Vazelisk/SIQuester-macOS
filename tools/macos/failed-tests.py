"""Prints full names of failed tests without their parameters.

usage: python3 failed-tests.py <report.trx>
"""
import sys
import xml.etree.ElementTree as xml

root = xml.parse(sys.argv[1]).getroot()
space = {"t": root.tag[1:].split("}")[0]}
failed = {item.get("testId") for item in root.iterfind(".//t:UnitTestResult", space) if item.get("outcome") == "Failed"}
names = set()

for test in root.iterfind(".//t:UnitTest", space):
    if test.get("id") in failed:
        method = test.find("t:TestMethod", space)
        names.add(f"{method.get('className')}.{method.get('name').split('(')[0]}")

print("\n".join(sorted(names)))
