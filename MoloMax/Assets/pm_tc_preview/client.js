// Bind to the room occupied at /pmtc. Never apply a screen-wide modifier.
const limits = {
    natural_ambient_multiplier: 1, artificial_int_ambient_multiplier: 2,
    ssao_inten: 12, postfx_vignetting_intensity: 1, postfx_desaturation: 1
};
let target;
function stop(reason) {
    const t = target;
    if (!t) return;
    target = null;
    if (t.created) {
        if (IsValidInterior(t.id) && (GetInteriorRoomTimecycle(t.id, t.index) | 0) === t.hash) {
            SetInteriorRoomTimecycle(t.id, t.index, t.original);
            RefreshInterior(t.id);
        }
        RemoveTimecycleModifier(t.name);
    }
    emitNet('pmTC:done');
    console.log('[Polymorph] ' + reason);
}
function inRoom() {
    const ped = PlayerPedId();
    return GetInteriorFromEntity(ped) === target.id && GetRoomKeyFromEntity(ped) === target.key;
}
onNet('pmTC:arm', () => {
    if (target) return;
    const ped = PlayerPedId(), id = GetInteriorFromEntity(ped), key = GetRoomKeyFromEntity(ped);
    const index = id && IsValidInterior(id) ? GetInteriorRoomIndexByHash(id, key) : -1;
    if (index <= 0) {
        emitNet('pmTC:done');
        return console.log('[Polymorph] Enter an interior room first.');
    }
    const name = 'pm_live_' + GetGameTimer();
    target = {id, key, index, name, hash: GetHashKey(name) | 0, last: GetGameTimer()};
});
onNet('pmTC:frame', (room, vars) => {
    const t = target;
    if (!t) return;
    if (!inRoom() || !room || String(GetInteriorRoomName(t.id, t.index)).toLowerCase() !== room)
        return stop('Room mismatch. Check the exported room name.');
    if (!vars || Object.entries(limits).some(([k,max]) => !Number.isFinite(vars[k]) || vars[k] < 0 || vars[k] > max))
        return stop('Invalid profile.');
    t.last = GetGameTimer();
    if (!t.created) {
        t.original = GetInteriorRoomTimecycle(t.id, t.index);
        if (CreateTimecycleModifier(t.name) < 0) return stop('Cannot create the preview modifier.');
        t.created = true;
    } else if ((GetInteriorRoomTimecycle(t.id, t.index) | 0) !== t.hash) {
        return stop('Another script changed the room.');
    }
    if (t.vars && Object.keys(limits).every(k => vars[k] === t.vars[k])) return;
    for (const k of Object.keys(limits)) {
        SetTimecycleModifierVar(t.name, k, vars[k], 0);
        if (!DoesTimecycleModifierHasVar(t.name, k)) return stop('Unsupported variable: ' + k);
    }
    if (!t.vars) {
        SetInteriorRoomTimecycle(t.id, t.index, t.hash);
        if ((GetInteriorRoomTimecycle(t.id, t.index) | 0) !== t.hash) return stop('Room binding failed.');
        console.log('[Polymorph] ' + room + ' preview active. /pmtc to restore.');
    }
    t.vars = vars;
    RefreshInterior(t.id);
});
setInterval(() => {
    if (target && (!inRoom() || GetGameTimer() - target.last > 3500)) stop('Preview ended.');
}, 200);
onNet('pmTC:stop', () => stop('Preview stopped or no live data from Polymorph.'));
on('onClientResourceStop', resource => { if (resource === GetCurrentResourceName()) stop('Preview closed.'); });
