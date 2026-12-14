// Test server only. Only an ACE-authorised player can subscribe. No inbound profile data.
const viewers = new Set();
const resource = GetCurrentResourceName();
let previous;
RegisterCommand('pmtc', id => {
    if (!id) return;
    if (viewers.delete(id)) emitNet('pmTC:stop', id);
    else {
        viewers.add(id);
        previous = null;
        emitNet('pmTC:arm', id);
    }
}, true);
on('playerDropped', () => viewers.delete(Number(global.source)));
onNet('pmTC:done', () => viewers.delete(Number(global.source)));

setInterval(() => {
    if (!viewers.size) return;
    const raw = LoadResourceFile(resource, 'pm-live.json');
    let data;
    try { if (raw && raw.length < 2048) data = JSON.parse(raw); } catch { return; }
    if (!data || !Number.isSafeInteger(data.sent) || Math.abs(Date.now() - data.sent) > 3000) {
        for (const id of viewers) emitNet('pmTC:stop', id);
        viewers.clear();
        return;
    }
    if (raw === previous) return;
    previous = raw;
    for (const id of viewers) emitNet('pmTC:frame', id, data.room, data.vars);
}, 100);
