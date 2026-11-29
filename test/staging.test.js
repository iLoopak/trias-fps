import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { WebSocket } from 'ws';
import { LAYOUT_SET } from '../shared/rules.js';

test('staging reserves the room, transfers command, and deploys the waiting peers together', { timeout: 12000 }, async t => {
  const server = spawn(process.execPath, ['server.js'], {
    env: { ...process.env, HOST: '127.0.0.1', PORT: '0', TRIAS_NATIVE_ONLY: '1' }, stdio: ['ignore','pipe','pipe'],
  });
  const peers = [];
  t.after(() => { for (const peer of peers) peer.terminate(); server.kill(); });
  const [line] = await Promise.race([
    once(server.stdout,'data'),
    once(server,'exit').then(([code])=>{ throw new Error('Staging test server exited before listening: '+code); }),
  ]);
  const origin = line.toString().match(/http:\/\/localhost:\d+/)[0].replace('localhost','127.0.0.1');
  async function connect(type,name,extra = {}) {
    const ws = new WebSocket(origin.replace('http:','ws:')+'/play');
    peers.push(ws);
    const queue = [];
    let wake;
    ws.on('message', raw => {queue.push(JSON.parse(raw)); wake?.();});
    await once(ws,'open');
    ws.send(JSON.stringify({type, name, room:'BAY-TEST', v:2, staging:true, layoutSet:LAYOUT_SET, mode:'tdm',
      arena:'relay', bots:false, intent:'join', ...extra}));
    return {ws, async next(type) {
      for (;;) {
        const index = queue.findIndex(m=>m.type===type);
        if (index>=0) return queue.splice(index,1)[0];
        await new Promise(resolve=>{wake=resolve;});
      }
    }};
  }
  const host=await connect('stage-create','Host');
  assert.equal((await host.next('staging')).host,true);
  const duplicate=await connect('stage-create','Duplicate');
  assert.equal((await duplicate.next('error')).type,'error');
  const guest=await connect('join','Guest');
  const roster=await guest.next('staging');
  assert.equal(roster.host,false);
  assert.deepEqual(roster.players.map(p=>p.name),['Host','Guest']);
  guest.ws.send(JSON.stringify({type:'stage-start'}));
  const third=await connect('join','Third');
  assert.equal((await third.next('staging')).players.length,3);
  assert.equal((await (await fetch(origin+'/health')).json()).rooms,0);
  host.ws.close();
  let promoted;
  do { promoted=await guest.next('staging'); } while (!promoted.host);
  assert.deepEqual(promoted.players.map(p=>p.name),['Guest','Third']);
  guest.ws.send(JSON.stringify({type:'stage-start'}));
  for (const member of [guest,third]) {
    assert.equal((await member.next('joined')).room,'BAY-TEST');
    const frame=await member.next('state');
    assert.equal(frame.players.length,2);
  }
});
