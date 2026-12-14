// node tools/test-timecycle.cjs [path to the editor's pm-live.json]
const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const path = require('node:path');
const data = process.argv[2] ? JSON.parse(fs.readFileSync(process.argv[2])) : {
    room: 'hall', vars: { natural_ambient_multiplier: .045, artificial_int_ambient_multiplier: .3,
        ssao_inten: 9.5, postfx_vignetting_intensity: .55, postfx_desaturation: .1 }
};
const root = path.join(__dirname, '../MoloMax/Assets/pm_tc_preview');
function run(file, api) {
    const handlers = {};
    vm.runInNewContext(fs.readFileSync(path.join(root, file), 'utf8'), {
        onNet: (n,f) => handlers[n] = f, on: (n,f) => handlers[n] = f,
        setInterval: f => handlers.tick = f, GetCurrentResourceName: () => 'pm_tc_preview', ...api
    });
    return handlers;
}
let now = 0, hash = 42, location = 1, removed = 0, created = 0, values = {}, unsupported = false;
const client = run('client.js', {
    PlayerPedId: () => 4, GetInteriorFromEntity: () => location, GetRoomKeyFromEntity: () => 77,
    GetInteriorRoomIndexByHash: () => 1, GetInteriorRoomName: () => 'Hall', IsValidInterior: id => id === 1,
    GetGameTimer: () => now, GetHashKey: () => 0x87654321, GetInteriorRoomTimecycle: () => hash,
    SetInteriorRoomTimecycle: (id,index,h) => { assert.equal(id,1); assert.equal(index,1); hash = h; },
    CreateTimecycleModifier: () => ++created, RemoveTimecycleModifier: () => ++removed,
    SetTimecycleModifierVar: (name,k,v,pair) => {assert.equal(pair,0); values[k] = v;},
    DoesTimecycleModifierHasVar: () => !unsupported, RefreshInterior: () => {}, emitNet: () => {}
});
const arm = client['pmTC:arm'], frame = client['pmTC:frame'];
function activate() { arm(); frame(data.room, data.vars); assert.equal(hash >>> 0, 0x87654321); }
activate();
assert.deepEqual(values, data.vars);
frame(data.room, {...data.vars, ssao_inten: 4});
assert.equal(values.ssao_inten,4);
assert.equal(created,1);
client['pmTC:stop'](); assert.equal(hash,42); assert.equal(removed,1);
arm(); frame('other',data.vars); assert.equal(created,1);
arm(); frame(data.room,{...data.vars, ssao_inten: 999}); assert.equal(created,1);
activate(); location = 0; client.tick(); assert.equal(hash,42); location = 1;
activate(); now += 4000; client.tick(); assert.equal(hash,42);
activate(); client.onClientResourceStop('pm_tc_preview'); assert.equal(hash,42);
unsupported = true; arm(); frame(data.room,data.vars); assert.equal(hash,42); unsupported = false;
activate(); hash = 213; client['pmTC:stop'](); assert.equal(hash,213);
assert.equal(removed,created);
console.log('PASS client simulation: five variables, live edit, stop, mismatch, invalid value, exit, timeout, resource stop, unsupported variable, external change');
let raw, command, sent = [];
const server = run('server.js', {
    RegisterCommand: (n,f,restricted) => {assert.equal(n,'pmtc'); assert.ok(restricted); command = f;},
    LoadResourceFile: () => raw, emitNet: (...args) => sent.push(args), global: {source: 5}
});
raw = JSON.stringify({...data, sent: Date.now()});
server.tick(); assert.equal(sent.length,0);
command(5); server.tick(); server.tick();
assert.equal(sent.length,2);
assert.equal(sent[1][0],'pmTC:frame'); assert.equal(sent[1][1],5);
assert.equal(sent[1][2], data.room); assert.equal(sent[1][3].ssao_inten,data.vars.ssao_inten);
raw = JSON.stringify({...data, sent: Date.now() - 5000});
server.tick(); assert.equal(sent[2][0],'pmTC:stop');
command(5); server.playerDropped(); server.tick(); assert.equal(sent.length,4);
console.log('PASS server simulation: ACE command, opt-in, subscriber only, unchanged data, stale data, disconnect');
