#!/bin/bash
# fullN.sh <run> <games> <max fights at once> <rounds per ring> [kill@s]: the maker sets the rule with ZL on the Create Arena screen;
# the others are told nothing beforehand. env OLD: games that run build-base (an OpenSmash without the rule), e.g. "3"
cd /c/OpenSmash/arena-groups-lab; r=$1; n=$2; k=$3; all=$(seq -s '' $n); rest=${all:1}
[ -e runs/$r ] && { echo "$r exists"; exit 1; }
(OLD=$OLD python run.py $r $n ${SECS:-7000} 1:SSBU_ARENA_GROUPS=1 SSBU_CAPTURE_EVERY=2 SSBU_RENDER_SCALE=1 SSBU_SHADER_PREWARM=0 $(for g in $(seq $n); do echo "$g:SSBU_FIGHT_HASH=C:/OpenSmash/arena-groups-lab/runs/$r/hash$g.txt"; done) $EXTRA > $r.txt 2>&1 &)
sleep $((50+n*12)); cat $r.txt; [ -e runs/$r/game1.log ] || { echo 'no game started'; exit 1; }
python pad.py $r $all B~3500 SDOWN~500 SRIGHT~500 A~5000 PLUS~3000 A~6000 SDOWN~500 A~4000; sleep 26
z=(); for i in $(seq 2 $k); do z+=(ZL~${ZLMS:-500}); done
[ -n "$CLIP" ] && touch runs/$r/cap1/REC
python pad.py $r 1 A~4000 "${z[@]}"; [ -n "$CLIP" ] && { sleep 2; mv runs/$r/cap1/REC runs/$r/cap1/norec; }; bash see.sh $r 1 $((6+k)); cp runs/$r/big1.jpg $r-rule.jpg
python pad.py $r 1 SDOWN~400 SDOWN~400 SRIGHT~500 SRIGHT~500 Y~2500 $([ $n -gt 6 ] && echo SRIGHT~600 SRIGHT~600) SDOWN~400 SRIGHT~600 PLUS~3000 $([ $n -gt 6 ] && echo A~3000) PLUS~5000 SRIGHT~500 A~5000 A~4000 A~3000
python pad.py $r $rest SDOWN~500 A~4000 SDOWN~500 A~5000 A~4000; sleep 52
[ -z "$TOGETHER" ] || { # (all at once, 8 s apart; then once more for who is missing)
for g in $(seq 2 ${HERE:-$n}); do python pad.py $r $g W~$(( (g-2)*8000+100 )) PLUS~6000 A~4000 SRIGHT~500 A~8000 A~4000 A~4000; done
for i in $(seq 110); do [ "$(grep -c 'joined <' runs/$r/lobby.log)" -ge ${HERE:-$n} ] && break; sleep 1; done; sleep 12
j=$(grep -c 'joined <' runs/$r/lobby.log); echo "$j of ${HERE:-$n} are in"; [ $j -ge ${HERE:-$n} ] || { cp runs/$r/big1.jpg $r-missing.jpg; exit 1; }; }
[ -n "$TOGETHER" ] || for g in $(seq 2 ${HERE:-$n}); do bash see.sh $r $g 38 PLUS~6000 A~4000 SRIGHT~500 A~8000 A~4000 A~4000; done
grep "joined <" runs/$r/lobby.log | cut -c1-60; cp runs/$r/look.png $r-stand.png
[ -n "$STANDONLY" ] && { touch runs/$r/STOOD; exit 0; }
for g in $(seq $n); do for try in 1 2 3; do m=$(grep -acE "station $((g-1)): group [0-9]" runs/$r/game$g.log); bash line6.sh $r $g; sleep 9; [ "$(grep -acE "station $((g-1)): group [0-9]" runs/$r/game$g.log)" -gt "$m" ] && break; echo "game $g not in line (try $try)"; done; done
bash see.sh $r 1 1; cp runs/$r/look.png $r-lined.png; grep -a "a place for station\|\[arena\] rule" runs/$r/game1.log
powershell -NoProfile -Command "\$o=Get-CimInstance Win32_OperatingSystem; 'free GB '+[int](\$o.FreePhysicalMemory/1MB)+', processor '+(Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average+' %'"
RINGS=${RINGS:-$k} python ring_many.py $r $n $4 $5; bash see.sh $r 1 1; cp runs/$r/look.png $r-end.png; python cmpmet.py $r
grep -hac "" /dev/null; for g in $(seq $n); do echo "game $g: stopped $(grep -ac '\*\*\* stopped' runs/$r/game$g.log), rule $(grep -a 'rule: at most' runs/$r/game$g.log | tail -1 | cut -c9-70)"; done
touch runs/$r/STOP; sleep 12; rm -rf runs/$r/cap?
