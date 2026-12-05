using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DreamMachine.Cli
{
    static class GidbObservatory
    {
        internal static void Write(string path, List<IList<string>> episodes,
            List<IList<string>> decisions, List<IList<string>> library)
        {
            using var output = File.CreateText(path);
            output.Write(@"<!doctype html>
<html lang=""en"">
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>GIDB Phase II observatory</title>
<style>
body{font:16px/1.45 system-ui,sans-serif;color:#192629;background:#f6f8f7;margin:0}
main{padding:2rem max(1rem,calc((100vw - 84rem)/2))}
header{border-bottom:1px solid #ced8d5;padding-bottom:1rem}
h1,h2{line-height:1.2}p{max-width:72ch}.filters{display:flex;flex-wrap:wrap;gap:1rem;margin:1.5rem 0}
label{display:grid;gap:.3rem;font-weight:600}select{font:inherit;padding:.35rem;border:1px solid #8ba29b;background:white}
section{margin:1.5rem 0;padding:1rem;background:white;border:1px solid #ced8d5;border-radius:.5rem}
.scroll{overflow-x:auto}table{border-collapse:collapse;width:100%;font-size:.88rem;min-width:40rem}
td,th{padding:.55rem;text-align:left;border-bottom:1px solid #e2e9e6;vertical-align:top}
th{background:#edf2ef}td{overflow-wrap:anywhere}summary{cursor:pointer;font-weight:600}
</style>
<main>
<header><h1>GIDB Phase II observatory</h1>
<p>Engineering trials from two discrete simulators. Feasibility is an evaluator annotation. Lower Brier loss means better calibrated predictions.</p></header>
<form class=""filters"" aria-label=""Trial filters"">
<label>Condition <select id=""condition""></select></label>
<label>Seed <select id=""seed""></select></label>
<label>Episode <select id=""episode""></select></label>
</form>
<section><h2>Developmental measurements</h2><div id=""summary"" class=""scroll""></div></section>
<section><h2>Library contributions</h2>
<p id=""contrast-description""></p><div id=""contrasts"" class=""scroll""></div></section>
<section><h2>Library I knowledge</h2><p id=""knowledge""></p></section>
<section><h2>Library II candidates and decisions</h2><div id=""timeline"" class=""scroll""></div></section>
<section><h2>Library III autobiographical evidence</h2><details><summary>Open history and revisions</summary>
<div id=""history"" class=""scroll""></div></details></section>
</main>
<script type=""application/json"" id=""observations"">");
            output.Write(JsonSerializer.Serialize(new { episodes, decisions, library }));
            output.Write(@"</script>
<script>
const data = JSON.parse(document.getElementById('observations').textContent);
const byId = id => document.getElementById(id);
const controls = ['condition', 'seed', 'episode'].map(byId);
const channelNames = ['Library I', 'Library II', 'Library III', 'Communication', 'Consolidation'];
function options(control, values, label = value => value) {
  const before = control.value;
  control.replaceChildren(...[...new Set(values)].map(value => new Option(label(value), value)));
  if ([...control.options].some(option => option.value === before)) control.value = before;
}
function channels(mask) {
  if (mask === 'restoration') return 'Access restoration';
  if (mask === '0') return '0 · All five restricted';
  if (mask === '31') return '31 · Full access';
  return mask + ' · ' + ['I', 'II', 'III', 'Communication', 'Consolidation']
    .filter((label, bit) => Number(mask) & (1 << bit)).join(', ');
}
function table(target, headers, rows) {
  const node = document.createElement('table');
  const head = node.createTHead().insertRow();
  for (const label of headers) {
    const th = document.createElement('th');
    th.scope = 'col'; th.textContent = label; head.append(th);
  }
  const body = node.createTBody();
  for (const row of rows) {
    const tr = body.insertRow();
    for (const value of row) tr.insertCell().textContent = value ?? '';
  }
  byId(target).replaceChildren(node);
}
function compareLibraries(episode) {
  const headers = ['Comparison', 'Success (pp)', 'Attempts', 'Brier loss'];
  if (episode.startsWith('restore-')) {
    const label = 'Restoration contrasts use the same seeds and checkpoints. Values are differences from masked access.';
    byId('contrast-description').textContent = label;
    const records = data.episodes.filter(row => row[1] === 'restoration');
    const masked = new Map(records.filter(row => row[2] === 'restore-masked').map(row => [row[0], row]));
    const differences = [
      ['Relevant records', records.filter(row => row[2] === 'restore-relevant')],
      ['Unrelated records', records.filter(row => row[2] === 'restore-unrelated')]
    ];
    table('contrasts', headers, differences.map(([label, arm]) =>
      [label, ...meanContrast(arm.map(row => [row, masked.get(row[0])]))]));
    return;
  }
  const trials = data.episodes.filter(row => row[2] === episode && row[1] !== 'restoration');
  if (trials.length === 0) {
    byId('contrast-description').textContent = 'This episode supplied material for the restoration control.';
    byId('contrasts').replaceChildren();
    return;
  }
  byId('contrast-description').textContent =
    'Differences average over matched seeds and the other channel settings. Interactions show how one channel changes the effect of enabling another.';
  const byTrial = new Map(trials.map(row => [row[0] + '/' + row[1], row]));
  const rows = [];
  const lookup = (seed, mask) => byTrial.get(seed + '/' + mask);
  for (let first = 0; first < channelNames.length; first++) {
    const a = 1 << first;
    const single = trials.filter(row => !(Number(row[1]) & a)).map(row =>
      [lookup(row[0], Number(row[1]) | a), row]);
    rows.push([channelNames[first], ...meanContrast(single)]);
    for (let second = first + 1; second < channelNames.length; second++) {
      const b = 1 << second;
      const pair = trials.filter(row => !(Number(row[1]) & (a | b))).map(row => {
        const base = Number(row[1]);
        return [lookup(row[0], base | a | b), lookup(row[0], base | b), lookup(row[0], base | a), row];
      });
      rows.push([channelNames[first] + ' × ' + channelNames[second], ...meanContrast(pair)]);
    }
  }
  table('contrasts', headers, rows);
}
function meanContrast(pairs) {
  return [4, 5, 9].map((column, index) => {
    const total = pairs.reduce((sum, rows) => sum + Number(rows[0][column]) - Number(rows[1][column]) -
      (rows.length === 4 ? Number(rows[2][column]) - Number(rows[3][column]) : 0), 0);
    const scale = index === 0 ? 100 : 1;
    return (scale * total / pairs.length).toFixed(index === 0 ? 2 : 3);
  });
}
function update() {
  const mask = controls[0].value;
  const arms = data.episodes.filter(row => row[1] === mask);
  options(controls[1], arms.map(row => row[0]));
  const seed = controls[1].value;
  const matching = arms.filter(row => row[0] === seed);
  options(controls[2], matching.map(row => row[2]));
  const episode = controls[2].value;
  const selected = data.decisions.filter(row => row[0] === seed && row[1] === mask && row[2] === episode);
  table('summary', ['Episode', 'Feasible', 'Effect', 'Attempts', 'Actions used', 'Chosen rollouts', 'Help requests', 'Brier'],
    matching.map(row => row.slice(2)));
  compareLibraries(episode);
  const usedGuide = selected.some(row => row[6].includes('library-I:guide:'));
  byId('knowledge').textContent = usedGuide
    ? 'The authored guide favored establishing a reference. Candidate rows link to each application.'
    : 'The authored guide supplied no candidate in this episode.';
  table('timeline', ['Attempt', 'Tick', 'Before', 'Candidates and evidence', 'Action', 'Recall', 'Generation', 'Forecast',
    'After', 'Effect', 'Linked outcome', 'Help', 'Prediction error'], selected.map(row =>
    [...row.slice(3), row[10] === '' ? '' : (Number(row[12]) - Number(row[10])).toFixed(3)]));
  const owner = episode === 'spatial-fresh' ? 'fresh' : episode.startsWith('restore-') ? episode : 'trained';
  const records = data.library.filter(row => row[0] === seed && row[1] === mask && row[2] === owner);
  table('history', ['Record', 'Source', 'Tick', 'Previous statement', 'Statement', 'Evidence'],
    records.map(row => row.slice(3)));
}
options(controls[0], data.episodes.map(row => row[1]), channels);
controls[0].value = '31';
for (const select of controls) select.addEventListener('change', update);
update();
</script>
</html>");
        }
    }
}
