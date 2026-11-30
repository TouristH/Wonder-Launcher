// SPDX-License-Identifier: GPL-3.0-only; additional terms in ADDITIONAL_TERMS.md.
import * as THREE from './three.module.min.js';

const $ = id => document.getElementById(id);
const canvas = $('stage'), roomName = $('room'), hint = $('hint'), nav = $('nav'), inspection = $('inspection');
const host = globalThis.chrome?.webview;
const send = (type, fields) => host?.postMessage({ type, ...fields });
const keys = new Set();
const controls = ['KeyW','KeyA','KeyS','KeyD','ArrowLeft','ArrowRight','ArrowUp','ArrowDown'];
const material = new Map();
const palette = { wood:0x836748, wall:0x464f48, trim:0x4d3826, grass:0x575e43, steel:0x586363,
    brass:0xb18a52, paper:0xe6d3a3, stand:0x804334, coal:0x252927, glass:0x878f7b, water:0x3e6267, lit:0xfcd88a };
const cube = new THREE.BoxGeometry();
const step = 0.26;
let renderer, space, room, model, mode, pointer, frame, last = 0, yaw = 0, pitch = 0;
let targets = [], map = new Map(), visited = new Set();
let crossingPending = false, inspected = null;
const scene = new THREE.Scene();
const camera = new THREE.PerspectiveCamera(62, 1, .05, 90);
const direction = new THREE.Vector3(), ray = new THREE.Raycaster();
scene.background = new THREE.Color(0x22282a);
scene.fog = new THREE.FogExp2(0x22282a, .023);
scene.add(new THREE.HemisphereLight(0xffedcb, 0x647675, 2.1));
const sun = new THREE.DirectionalLight(0xffd1a1, 2.5);
sun.position.set(-4, 9, 1);
scene.add(sun);

const point = (east, north) => ({ east, north });
const distance = (a, b) => Math.hypot(a.east - b.east, a.north - b.north);
const current = () => point(camera.position.x, -camera.position.z);
const deckWidth = 1.7;
const assembled = bridge => bridge?.jointsConnected && bridge.nearBoard && bridge.farBoard;
function bridgeBank(bridge, north) {
    return north < bridge.nearNorth ? -1 : north > bridge.farNorth ? 1 : 0;
}
function sameBank(p) {
    const { bridge } = room;
    return !bridge || bridgeBank(bridge, current().north) === bridgeBank(bridge, p.north);
}
function box(group, p, y, w, h, d, color) {
    if (!material.has(color)) material.set(color, new THREE.MeshLambertMaterial({ color: palette[color] }));
    const mesh = new THREE.Mesh(cube, material.get(color));
    mesh.position.set(p.east, y, -p.north);
    mesh.scale.set(w, h, d);
    group.add(mesh);
    return mesh;
}
function wall(group, room, fixed, from, to, northWall) {
    const ports = room.portals.filter(door => Math.abs((northWall ? door.center.north : door.center.east) - fixed) < .01)
        .sort((a,b) => (northWall ? a.center.east - b.center.east : a.center.north - b.center.north));
    const segment = (a,b,y,h,color) => {
        if (b <= a) return;
        const middle = (a + b) / 2;
        box(group, northWall ? point(middle,fixed) : point(fixed,middle), y,
            northWall ? b-a : .12, h, northWall ? .12 : b-a, color);
    };
    let tail = from;
    for (const door of ports) {
        const center = northWall ? door.center.east : door.center.north;
        segment(tail,center-1,1.45,2.9,'wall');
        segment(center-1,center+1,2.62,.56,'trim');
        segment(center-1,center-.87,1.17,2.34,'trim');
        segment(center+.87,center+1,1.17,2.34,'trim');
        if (door.window) segment(center-.87,center+.87,.52,1.04,'wall');
        else if (door.lockedReason && door.showLockedPanel !== false) segment(center-.86,center+.86,1.16,2.32,'wood');
        segment(center-.87,center+.87,.022,.045,'brass');
        tail = center+1;
    }
    segment(tail,to,1.45,2.9,'wall');
}
function floor(group, room) {
    const {min,max,bridge} = room;
    const east = (min.east + max.east) / 2;
    function slats(from,to,color) {
        const count = Math.ceil((to-from) / .52);
        const width = (to-from) / count;
        for (let i=0;i<count;i++) box(group,point(east,from+(i+.5)*width),-.075,max.east-min.east,.15,width-.022,color);
    }
    const gap = bridge ?? room.floorGap;
    if (gap) {
        const { nearNorth, farNorth } = gap;
        const middle = (nearNorth+farNorth)/2, length = farNorth-nearNorth;
        slats(min.north,nearNorth,'grass'); slats(farNorth,max.north,'grass');
        box(group,point(east,middle),-1.12,max.east-min.east,.1,length,'water');
        if (bridge?.jointsConnected) for (const dx of [-.92,.92])
            box(group,point(bridge.east+dx,middle),-.11,.12,.12,length,'trim');
        if (bridge?.nearBoard) box(group,point(bridge.east,nearNorth+length/4),-.07,deckWidth,.14,length/2,'wood');
        if (bridge?.farBoard) box(group,point(bridge.east,farNorth-length/4),-.07,deckWidth,.14,length/2,'wood');
        if (bridge?.sideStep) {
            box(group,point(bridge.east+1.7,nearNorth+.43),-.07,.9,.14,.86,'wood');
            box(group,point(bridge.east+2.13,nearNorth+.43),.36,.08,.75,.86,'trim');
        }
        if (bridge?.doorLit) for (const dx of [-.66,.66])
            box(group,point(bridge.east+dx,max.north-.12),2.39,.22,.14,.1,'lit');
    } else slats(min.north,max.north,'wood');
    wall(group,room,min.north,min.east,max.east,true);
    wall(group,room,max.north,min.east,max.east,true);
    wall(group,room,min.east,min.north,max.north,false);
    wall(group,room,max.east,min.north,max.north,false);
}
function prop(group,{center,kind},target) {
    const {east,north} = center;
    if (kind === 'chair') {
        for (const dx of [-.21,.21]) for (const dn of [-.21,.21]) box(group,point(east+dx,north+dn),.22,.06,.44,.06,'trim');
        box(group,center,.46,.49,.08,.49,'wood');
        box(group,point(east,north-.22),.75,.47,.5,.07,'wood');
    } else if (kind === 'lamp') {
        box(group,center,1.05,.08,2.1,.08,'steel'); box(group,center,2.1,.4,.18,.38,'brass');
    } else if (kind === 'coal') {
        box(group,center,.25,.66,.5,.54,'trim');
        box(group,center,.5,.56,.09,.43,'coal');
        const lid = box(group,point(east,north+.22),.66,.68,.08,.4,'wood');
        lid.rotation.x = -.6;
    } else if (kind === 'sign') {
        box(group,center,.43,.24,.86,.24,'trim');
        box(group,center,.95,.58,.36,.08,'paper');
    } else {
        const cabinet = kind === 'cabinet', w = cabinet ? 1.65 : 1.45, depth = cabinet ? .62 : .78;
        box(group,center,cabinet ? .59 : .41,w*.91,cabinet ? 1.18 : .82,depth*.8,cabinet ? 'steel' : 'trim');
        box(group,center,cabinet ? 1.22 : .84,w,.1,depth,'wood');
        const y = cabinet ? 1.35 : .94;
        const color = ({ rail:'steel', coal:'coal', book:'paper', desk:'paper', terminal:'glass' })[kind] ?? 'brass';
        box(group,center,y,w*.53,kind === 'terminal' ? .36 : .11,depth*.58,color);
        if (kind === 'rail') for (const dx of [-.36,0,.36]) box(group,point(east+dx,north),y+.08,.055,.05,.62,'brass');
    }
    if (target) group.traverse(node => { if (node.isMesh) { node.userData.target = target; targets.push(node); } });
}
function batchScenery(group) {
    const batches = new Map(), scenery = [];
    group.traverse(mesh => {
        if (!mesh.isMesh || mesh.userData.target) return;
        if (!batches.has(mesh.material)) batches.set(mesh.material, []);
        mesh.updateMatrix();
        batches.get(mesh.material).push(mesh.matrix);
        scenery.push(mesh);
    });
    for (const mesh of scenery) mesh.removeFromParent();
    for (const [surface, matrices] of batches) {
        const batch = new THREE.InstancedMesh(cube, surface, matrices.length);
        matrices.forEach((matrix, index) => batch.setMatrixAt(index, matrix));
        group.add(batch);
    }
}
function setSpace(data, pose) {
    if (!Array.isArray(data?.rooms) || !data.rooms.length) return;
    const old = space, oldRoom = room?.id;
    space = data;
    map = new Map(data.rooms.map(room => [room.id, room]));
    if (!old || old.key !== data.key) visited = new Set();
    if (!old || old.key !== data.key || old.rooms[0].id !== data.rooms[0].id || !map.has(oldRoom)) {
        visit(data.rooms[0]);
        if (!old && pose?.key === data.key && pose.home === room.id && map.has(pose.room)) {
            const target = map.get(pose.room);
            const values = [pose.east,pose.north,pose.yaw,pose.pitch];
            if (values.every(Number.isFinite) && pose.east > target.min.east && pose.east < target.max.east &&
                pose.north > target.min.north && pose.north < target.max.north) {
                visit(target);
                if (!blocked(pose)) {
                    camera.position.set(pose.east,1.54,-pose.north); yaw=pose.yaw; pitch=pose.pitch;
                }
            }
        }
    } else {
        room = map.get(oldRoom);
        if (blocked(current())) look(room.start,room.lookAt);
    }
    if (model) {
        scene.remove(model);
        for (const child of model.children) if (child.isInstancedMesh) child.dispose();
    }
    model = new THREE.Group();
    targets = [];
    for (const place of data.rooms) {
        floor(model,place);
        for (const item of place.objects) {
            const fixture = new THREE.Group();
            prop(fixture,item, item.detail || item.actions?.length ? item : null);
            model.add(fixture);
        }
    }
    batchScenery(model);
    scene.add(model);
    if (!assembled(room.bridge) || room.bridge?.crossed) crossingPending = false;
    if (inspected) {
        const item = room.objects.find(item => item.name === inspected);
        if (item && sameBank(item.center)) show(item, true);
        else closeInspection();
    }
    refreshNav(); request();
}
function visit(place, door) {
    room = place; visited.add(room.id);
    if (door) {
        const { min,max } = place;
        const p = point(THREE.MathUtils.clamp(door.east,min.east+1,max.east-1),
            THREE.MathUtils.clamp(door.north,min.north+1,max.north-1));
        look(p,place.lookAt);
    } else look(place.start,place.lookAt);
    closeInspection();
    roomName.textContent = room.name;
    hint.textContent = '';
    refreshNav(); request();
}
function look(from, at) {
    camera.position.set(from.east,1.54,-from.north);
    yaw = Math.atan2(at.east-from.east, at.north-from.north); pitch = 0;
}
function cross(door) {
    if (!space.movementEnabled) return;
    if (door.window || door.lockedReason || !map.has(door.roomId)) {
        hint.textContent = door.lockedReason || '观察窗不能通行。'; return;
    }
    if (!sameBank(door.center)) return;
    visit(map.get(door.roomId),door.center);
}
function blocked(p) {
    const { bridge } = room;
    if (bridge && bridgeBank(bridge,p.north) === 0) {
        const onDeck = assembled(bridge) && Math.abs(p.east-bridge.east) <= deckWidth/2-.17;
        const onSide = bridge.sideStep && p.north < bridge.nearNorth+.71 && Math.abs(p.east-bridge.east-1.7)<.31;
        if (!onDeck && !onSide) return true;
    }
    return room.objects.some(item=>item.kind!=='lamp' && distance(p,item.center)<.67);
}
function move(dx,dn) {
    if (!space.movementEnabled || (!dx && !dn)) return;
    const {min,max} = room;
    const p = point(camera.position.x+dx,-camera.position.z+dn);
    if (p.east < min.east+step || p.east > max.east-step || p.north < min.north+step || p.north > max.north-step) {
        const door = room.portals.find(door=>distance(p,door.center)<.78);
        if (door) cross(door);
        return;
    }
    if (blocked(p)) return;
    const previous = current();
    camera.position.x=p.east; camera.position.z=-p.north; reportMovement();
    const { bridge } = room;
    if (bridge && bridgeBank(bridge,previous.north) !== bridgeBank(bridge,p.north)) {
        refreshNav();
        if (inspected) closeInspection();
        if (assembled(bridge) && !bridge.crossed && !crossingPending && previous.north <= bridge.farNorth && p.north > bridge.farNorth) {
            crossingPending = true;
            send('crossed',{ id:bridge.crossActionId });
        }
    }
}
let lastMovementReport = -Infinity;
function reportMovement() {
    const now = performance.now();
    if (now - lastMovementReport < 75) return;
    lastMovementReport = now;
    send('moved');
}
function button(label, run, target = nav) {
    const el = document.createElement('button'); el.type = 'button'; el.textContent = label;
    el.addEventListener('click',run); target.append(el); return el;
}
function refreshNav() {
    nav.replaceChildren(); nav.hidden = !mode || !room;
    $('mapButton').setAttribute('aria-expanded',mode==='map');
    $('pointButton').setAttribute('aria-expanded',mode==='points');
    if (nav.hidden) return;
    if (mode==='map') {
        const prior = document.createElement('span'); prior.textContent = [...visited].map(id=>map.get(id)?.name).filter(Boolean).join(' · ');
        nav.append(prior);
        for (const door of room.portals.filter(door=>sameBank(door.center))) button(door.name,()=>cross(door)).title = door.lockedReason ?? '';
    } else {
        if (sameBank(room.start)) button('入口',()=>{ look(room.start,room.lookAt); request(); });
        for (const item of room.objects.filter(item=>sameBank(item.center) && (item.detail || item.actions?.length))) button(item.name,()=>{
            const candidates = [-1.35,1.35].map(offset=>point(item.center.east,item.center.north+offset));
            const position = candidates.find(p=>p.north > room.min.north+.4 && p.north < room.max.north-.4 && sameBank(p) && !blocked(p));
            if (position) look(position,item.center);
            savePose(); show(item); request();
        });
    }
}
function closeInspection() { inspected = null; inspection.hidden = true; }
function show(item, restoring = false) {
    const restore = restoring && inspection.contains(document.activeElement);
    const focusedAction = restore ? document.activeElement.dataset.action : null;
    inspected = item.name;
    inspection.replaceChildren(); inspection.hidden = false;
    const heading = document.createElement('h2'); heading.textContent = item.name; inspection.append(heading);
    if (item.detail) { const text = document.createElement('p'); text.textContent = item.detail; inspection.append(text); }
    let focus;
    for (const {id,label} of item.actions ?? []) {
        const action = button(label,()=>send('action',{ id }),inspection);
        action.dataset.action = id;
        if (focusedAction === id) focus = action;
    }
    const close = button('收起',()=>{ closeInspection(); canvas.focus(); },inspection);
    if (restore) (focus ?? close).focus();
}
function orient() {
    direction.set(Math.sin(yaw)*Math.cos(pitch),Math.sin(pitch),-Math.cos(yaw)*Math.cos(pitch));
    camera.lookAt(camera.position.clone().add(direction));
}
function request() { frame ??= requestAnimationFrame(draw); }
function draw(now) {
    frame = undefined;
    const delta = last ? Math.min(.06,(now-last)/1000) : 0;
    last = now;
    if (room && document.activeElement === canvas && keys.size) {
        const forward = Number(keys.has('KeyW'))-Number(keys.has('KeyS'));
        const lateral = Number(keys.has('KeyD'))-Number(keys.has('KeyA'));
        yaw += delta * 1.8 * (Number(keys.has('ArrowRight'))-Number(keys.has('ArrowLeft')));
        pitch = THREE.MathUtils.clamp(pitch + delta*(Number(keys.has('ArrowUp'))-Number(keys.has('ArrowDown'))),-.72,.72);
        if (forward || lateral) move(delta*2.7*(Math.sin(yaw)*forward+Math.cos(yaw)*lateral),
            delta*2.7*(Math.cos(yaw)*forward-Math.sin(yaw)*lateral));
        request();
    }
    const width = canvas.clientWidth, height = canvas.clientHeight;
    if (!width || !height) return;
    if (width !== renderer.getSize(direction).x || height !== direction.y) renderer.setSize(width,height,false);
    const daylight = room?.bridge?.morning;
    sun.intensity = daylight ? 3.6 : 2.5;
    sun.position.set(daylight ? 6 : -4, daylight ? 3 : 9, daylight ? 18 : 1);
    camera.aspect = width/height; camera.updateProjectionMatrix(); orient(); renderer.render(scene,camera);
}
function savePose() {
    if (room) send('pose', { key:space.key, home:space.rooms[0].id, room:room.id, ...current(), yaw, pitch });
}
function stop() { keys.clear(); pointer=undefined; last=0; savePose(); }
canvas.addEventListener('blur',stop); window.addEventListener('blur',stop);
document.addEventListener('visibilitychange',stop);
canvas.addEventListener('focus',()=>send('focus'));
canvas.addEventListener('blur',()=>send('blur'));
canvas.addEventListener('keydown',event=>{
    if (event.code==='Escape') {
        if (!inspection.hidden) closeInspection(); else { canvas.blur(); send('release'); }
        event.preventDefault(); return;
    }
    if (!controls.includes(event.code)) return;
    event.preventDefault(); keys.add(event.code); request();
});
window.addEventListener('keyup',event=>{ if (keys.delete(event.code) && keys.size===0) savePose(); });
canvas.addEventListener('pointerdown',event=>{
    if (event.button!==0) return;
    canvas.focus(); pointer={x:event.clientX,y:event.clientY,moved:false}; canvas.setPointerCapture(event.pointerId);
});
canvas.addEventListener('pointercancel',stop);
canvas.addEventListener('pointermove',event=>{
    if (!pointer) return;
    const dx=event.clientX-pointer.x, dy=event.clientY-pointer.y;
    if (dx || dy) { pointer={x:event.clientX,y:event.clientY,moved:pointer.moved || Math.abs(dx)+Math.abs(dy)>2};
        yaw -= dx*.007; pitch=THREE.MathUtils.clamp(pitch+dy*.007,-.72,.72); request(); }
});
canvas.addEventListener('pointerup',event=>{
    const was = pointer; pointer=undefined;
    if (was?.moved) savePose();
    if (!was || was.moved || !room) return;
    const r=canvas.getBoundingClientRect();
    ray.setFromCamera({ x:2*(event.clientX-r.left)/r.width-1, y:1-2*(event.clientY-r.top)/r.height },camera);
    const hit=ray.intersectObjects(targets,false).find(hit=>room.objects.includes(hit.object.userData.target) &&
        sameBank(hit.object.userData.target.center) && distance(current(),hit.object.userData.target.center)<2.8);
    if (hit) show(hit.object.userData.target);
});
for (const [id,view] of [['mapButton','map'],['pointButton','points']]) $(id).addEventListener('click',()=>{
    mode=mode===view ? null : view; refreshNav();
});

try {
    renderer = new THREE.WebGLRenderer({ canvas, antialias:true });
    renderer.setPixelRatio(Math.min(devicePixelRatio,1.5));
    new ResizeObserver(request).observe(canvas);
    host?.addEventListener('message',event=>setSpace(event.data.space,event.data.pose));
    if (!host) window.addEventListener('wonder-stage',event=>setSpace(event.detail));
    send('ready'); request();
} catch {
    send('unavailable'); hint.textContent = '三维场地暂不可用。';
}
