#!/bin/bash
# Runs tests. It is used by GitHub Actions.
#
# Of the tests of the interface only those are taken which depend on the system or go the whole way of a user: a Mac of GitHub needs almost an hour
# for all of them, and the rest of the code works in the same way on every system. The --all option runs everything.
#
# Failed tests are repeated once: shared computers of GitHub sometimes stop for a second or two, and tests of the interface notice it.
# A test which fails twice, many failed tests or a crash of the process are errors.
#
# usage: bash tools/macos/run-tests.sh [--all] [project.csproj ...]
set -uo pipefail
cd "$(dirname "$0")/../.."

short="MacSystemTests MacWindowTests MacInputTests MainMenuTests ShellTests MediaPlaybackTests QuestionPlayerTests SpellingInteropTests SpellingFieldTests EditorScenarioTests UserJourneyTests"
filter=$(for class in $short; do printf '|FullyQualifiedName~.%s.' "$class"; done)
[ "${1:-}" != "--all" ] || { filter=""; shift; }

max_repeated=5
result=0
projects=("$@")
[ $# -gt 0 ] || while IFS= read -r project; do projects+=("$project"); done < <(find test -name '*.Tests.csproj' | sort)

# A test which waits for something forever is stopped, otherwise the job would last until its own limit
run() { dotnet test "$1" --configuration Release --verbosity quiet --logger "console;verbosity=minimal" --blame-hang-timeout 15m --blame-hang-dump-type none "${@:2}"; }

for project in "${projects[@]}"; do
    report="$PWD/artifacts/$(basename "$project" .csproj).trx"
    rm -f "$report"

    if [ -n "$filter" ] && [[ "$project" == */SIQuester.Avalonia.Tests.csproj ]]; then
        run "$project" --logger "trx;LogFileName=$report" --filter "${filter:1}" && continue
    else
        run "$project" --logger "trx;LogFileName=$report" && continue
    fi

    failed=$(python3 tools/macos/failed-tests.py "$report" 2>/dev/null)
    count=$(printf '%s' "$failed" | grep -c .)

    if [ "$count" -eq 0 ] || [ "$count" -gt "$max_repeated" ]; then
        result=1
        continue
    fi

    echo "::warning::Repeated tests: $(echo "$failed" | paste -sd ' ' -)"
    run "$project" --no-build --filter "$(echo "$failed" | sed 's/^/FullyQualifiedName~/' | paste -sd '|' -)" || result=1
done

exit $result
