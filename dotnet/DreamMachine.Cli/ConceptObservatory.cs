using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DreamMachine.Cli
{
    static class ConceptObservatory
    {
        internal static void Write(string folder, List<IList<string>> sessions, List<IList<string>> timeline,
            List<IList<string>> heldOut, List<IList<string>> history)
        {
            string directory = Path.Combine(folder, "phase3-individuals");
            Directory.CreateDirectory(directory);
            var grouped = new[] { sessions, timeline, heldOut, history }
                .Select(table => table.ToLookup(row => row[0])).ToArray();
            var people = grouped[0].Select(group => group.Key).ToArray();
            foreach (string seed in people)
            {
                var tables = grouped.Select(table => table[seed]);
                File.WriteAllText(Path.Combine(directory, seed + ".js"), "receive(" + JsonSerializer.Serialize(tables) + ");");
            }
            File.WriteAllText(Path.Combine(folder, "phase3_observatory.html"), @"<!doctype html>
<html lang=""en"">
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>GIDB Phase III observatory</title>
<style>
body{margin:0;background:#f6f8f7;color:#192629;font:16px/1.5 system-ui,sans-serif}
main{max-width:86rem;margin:auto;padding:2rem 1rem}
h1,h2{line-height:1.2}header{border-bottom:1px solid #ced8d5}
form{display:flex;flex-wrap:wrap;gap:1rem;margin:1.5rem 0}
label{display:grid;gap:.3rem;font-weight:600}select{font:inherit;padding:.35rem;background:white;border:1px solid #8ba29b}
section,details{margin:1rem 0;padding:1rem;border:1px solid #ced8d5;border-radius:.5rem;background:white}
summary{font-weight:600;cursor:pointer}.scroll{overflow-x:auto}
table{border-collapse:collapse;width:100%;font-size:.875rem}
td,th{padding:.45rem;text-align:left;vertical-align:top;border-bottom:1px solid #e2e9e6}
th{background:#edf2ef}td{overflow-wrap:anywhere}
</style>
<main>
<header><h1>GIDB Phase III observatory</h1>
<p>Individual development across apparatus sessions and the unfamiliar route. Controls 0 and 1 intervene. Control 2 withholds action. A blank outcome accompanies a request for help.</p></header>
<form aria-label=""Timeline filters"">
<label>Seed <select id=""seed""></select></label>
<label>Condition <select id=""condition""></select></label>
<label>Session <select id=""session""></select></label>
</form>
<p id=""status"" role=""status""></p>
<section><h2>Session outcomes</h2><div id=""sessions"" class=""scroll""></div></section>
<section><h2>Decisions and observed outcomes</h2><div id=""timeline"" class=""scroll""></div></section>
<details><summary>Held-out interventions</summary><div id=""held-out"" class=""scroll""></div></details>
<details><summary>Autobiographical history</summary><div id=""history"" class=""scroll""></div></details>
</main>
<script>
const people = " + JsonSerializer.Serialize(people) + @";
const node = id => document.getElementById(id);
let data = [[], [], [], []];
let request;
function key(row) { return row.slice(1, 6).join(' / '); }
function options(id, values, preferred) {
  const select = node(id);
  const before = select.value;
  const unique = [...new Set(values)];
  select.replaceChildren(...unique.map(value => new Option(value, value)));
  if (unique.includes(before)) select.value = before;
  else if (unique.includes(preferred)) select.value = preferred;
}
function show(id, headers, rows) {
  const table = document.createElement('table');
  const head = table.createTHead().insertRow();
  for (const label of headers) {
    const cell = document.createElement('th');
    cell.scope = 'col'; cell.textContent = label; head.append(cell);
  }
  const body = table.createTBody();
  for (const row of rows) {
    const tr = body.insertRow();
    for (const field of row) tr.insertCell().textContent = field ?? '';
  }
  node(id).replaceChildren(table);
}
function update() {
  const filter = node('condition').value;
  const sessions = data[0].filter(row => key(row) === filter);
  options('session', sessions.map(row => row[6]), sessions[sessions.length - 1]?.[6]);
  const current = node('session').value;
  const decisions = data[1].filter(row => key(row) === filter && row[6] === current);
  const probes = data[2].filter(row => key(row) === filter && row[6] === current);
  const journal = data[3].filter(row => key(row) === filter);
  const columns = ['Submitted', 'Completed', 'Signals', 'Control', 'Forecast', 'Effect', 'Cost',
    'Hypothesis', 'Latest evidence and priors', 'Alternatives', 'Outcome record'];
  show('sessions', ['Session', 'Attempts', 'Effects', 'Elapsed ticks', 'Help', 'Cost', 'Brier'], sessions.map(row => row.slice(6)));
  show('timeline', columns, decisions.map(row => row.slice(7)));
  show('held-out', ['Matched block', 'End marker', ...columns.slice(2)], probes.map(row => row.slice(7)));
  show('history', ['Tick', 'Record', 'Source', 'Previous', 'Statement', 'Evidence', 'Confidence'], journal.map(row => row.slice(6)));
}
function receive(tables) {
  if (tables[0][0]?.[0] !== node('seed').value) return;
  data = tables;
  node('status').textContent = '';
  options('condition', data[0].map(key), 'Acquired / older / 31 / predictive / acquisition');
  update();
}
function loadIndividual() {
  if (request) request.remove();
  data = [[], [], [], []];
  options('condition', []);
  update();
  node('status').textContent = 'Loading individual history.';
  request = document.createElement('script');
  request.src = 'phase3-individuals/' + node('seed').value + '.js';
  request.onerror = () => node('status').textContent = 'Keep the individual data folder beside this report.';
  document.body.append(request);
}
options('seed', people);
node('seed').addEventListener('change', loadIndividual);
node('condition').addEventListener('change', update);
node('session').addEventListener('change', update);
loadIndividual();
</script>
</html>");
        }
    }
}
