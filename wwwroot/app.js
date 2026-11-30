'use strict';

const byId = (id) => document.getElementById(id);
const numberFormat = new Intl.NumberFormat('es-PE');
const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
const searchForm = byId('search-form');
const searchPanel = byId('search-panel');
const results = byId('resultados');
const tabs = [...document.querySelectorAll('[role="tab"][data-mode]')];
const dniInput = byId('search-dni');
const surnamesInput = byId('search-surnames');
const namesInput = byId('search-names');
const matchInput = byId('search-match');
const previous = byId('previous');
const next = byId('next');
const createForm = byId('create-form');
const lookupForm = byId('lookup-form');
const dialog = byId('record-dialog');
const dismissDialog = byId('dialog-close');
const cancelDelete = byId('cancel-delete');
const confirmDelete = byId('confirm-delete');

let currentSearch;
let searchRequest;
let needsRefresh = false;
let showingRecords;
let selectedRecord;
let dialogTrigger;
let confirmingDelete = false;
let submittingDelete = false;
let toastTimer;
let statusRequest;

class MotorError extends Error {
  constructor(message, status = 0) {
    super(message);
    this.status = status;
  }
}


// Standalone demonstration: no .NET server or network access required.
const demoKey = 'unt-identidad-demo-v1';
const sampleRecords = [
 {dni:'23581406',apellidos:'García Torres',nombres:'Lucía Valeria'},
 {dni:'00000001',apellidos:'García Ríos',nombres:'Mateo Luis'},
 {dni:'00000002',apellidos:'García Vega',nombres:'Ana Lucía'},
 {dni:'00000003',apellidos:'Rojas Silva',nombres:'Valeria Sofía'},
 {dni:'00000004',apellidos:'Vega Flores',nombres:'Lucía Elena'},
 {dni:'00000005',apellidos:'Paredes Luna',nombres:'Diego Martín'},
 {dni:'00000006',apellidos:'Castro Salas',nombres:'Elena Isabel'},
 {dni:'00000007',apellidos:'Torres Ramos',nombres:'Daniel José'}];
let storageAvailable=true;
let demoState={rows:sampleRecords,altas:sampleRecords.length,bajas:0};
try { const stored=JSON.parse(localStorage.getItem(demoKey)); if(stored && Array.isArray(stored.rows)) demoState=stored; } catch {storageAvailable=false;}
const norm=v=>String(v??'').normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLowerCase().trim().replace(/\s+/g,' ');
let demoMap=new Map(demoState.rows.map(r=>[r.dni,r]));
function saveDemo(){demoState.rows=[...demoMap.values()];try{localStorage.setItem(demoKey,JSON.stringify(demoState));}catch{storageAvailable=false;}}
async function demoApi(path,options={}){
 if(options.signal?.aborted)throw new DOMException('Aborted','AbortError');
 const url=new URL(path,'https://demo.invalid');const p=url.searchParams;const method=options.method||'GET';
 if(url.pathname==='/api/estado')return {activos:demoMap.size,cubetas:0,alturaAvl:0,altas:demoState.altas,bajas:demoState.bajas,bytes:new TextEncoder().encode(JSON.stringify(demoState)).length};
 if(url.pathname==='/api/buscar'){
  const start=performance.now();const dni=p.get('dni');const mode=p.get('modo')||'prefijo';
  const matches=(a,b)=>!b||(mode==='exacta'?norm(a)===norm(b):mode==='contiene'?norm(a).includes(norm(b)):norm(a).startsWith(norm(b)));
  let list=(dni?[demoMap.get(dni)].filter(Boolean):[...demoMap.values()]).filter(r=>matches(r.apellidos,p.get('apellidos'))&&matches(r.nombres,p.get('nombres')));
  list.sort((a,b)=>norm(a.apellidos).localeCompare(norm(b.apellidos))||norm(a.nombres).localeCompare(norm(b.nombres))||a.dni.localeCompare(b.dni));
  const cursor=p.get('despues');const i=cursor?list.findIndex(r=>r.dni===cursor)+1:0;
  return {registros:list.slice(i,i+30),hayMas:list.length>i+30,indice:dni?'Map JS · demo':'Filtro JS · demo',totalNs:(performance.now()-start)*1e6};
 }
 if(url.pathname==='/api/registros'&&method==='POST'){
  const v=options.body;const r={dni:v.get('dni'),apellidos:v.get('apellidos')?.trim(),nombres:v.get('nombres')?.trim()};
  if(!/^\d{8}$/.test(r.dni)||!r.apellidos||!r.nombres)throw new MotorError('Datos incompletos o inválidos.',400);
  if(demoMap.has(r.dni))throw new MotorError('El DNI ya está registrado.',409);
  demoMap.set(r.dni,r);demoState.altas++;saveDemo();return r;
 }
 if(url.pathname==='/api/registros'&&method==='DELETE'){
  if(!demoMap.delete(p.get('dni')))throw new MotorError('Registro no encontrado.',404);
  demoState.bajas++;saveDemo();return {ok:true};
 }
 throw new MotorError('Operación no disponible en la demostración.',404);
}

const requestedMode = new URLSearchParams(location.search).get('modo');
const dataMode = requestedMode === 'motor' || (requestedMode !== 'demo' && location.port === '8080') ? 'motor' : 'demo';
const isMotor = dataMode === 'motor';
async function motorApi(path, options) {
  let response;
  try {
    response = await fetch(path, options);
  } catch (error) {
    if (error.name === 'AbortError') throw error;
    throw new MotorError('No se pudo conectar con el motor local. Revisa que esté iniciado.');
  }
  const data = await response.json().catch((error) => {
    if (error.name === 'AbortError') throw error;
    throw new MotorError('El motor devolvió una respuesta que no se pudo leer.', response.status);
  });
  if (!response.ok) throw new MotorError(data?.error || 'La operación falló.', response.status);
  return data;
}

async function api(path, options={}) { return isMotor ? motorApi(path, options) : demoApi(path, options); }
const notice=document.querySelector('.demo-notice');
if(isMotor){notice.textContent='Modo motor .NET · Padrón en SQL Server con índices Hash y AVL en memoria. Proyecto académico: utilizar únicamente datos sintéticos.';}
const modeSelect=byId('data-mode'); modeSelect.value=dataMode;
modeSelect.addEventListener('change',()=>{const url=new URL(location.href);url.searchParams.set('modo',modeSelect.value);url.hash='buscador';location.href=url.href;});
byId('mode-hint').textContent=isMotor?'Consultas contra la API del motor .NET. Abre esta web desde el propio motor (http://localhost:8080).':'Padrón ficticio guardado en este navegador. Las métricas Hash/AVL reales solo aparecen en el modo motor .NET.';

function setMessage(id, message = '') {
  const element = byId(id);
  element.hidden = !message;
  element.textContent = message;
}

function connectionStatus(connected) {
  byId('connection-dot').classList.toggle('online', connected);
  const label = byId('connection-label');
  const message = isMotor ? (connected ? 'Motor conectado' : 'Motor no disponible') : (connected ? 'Demo local activa' : 'Demo no disponible');
  if (label.textContent !== message) label.textContent = message;
}

async function updateStatus() {
  statusRequest?.abort();
  const controller = new AbortController();
  statusRequest = controller;
  try {
    const state = await api('/api/estado', {signal: controller.signal});
    if (statusRequest !== controller) return;
    byId('active-count').textContent = numberFormat.format(state.activos);
    byId('bucket-count').textContent = isMotor ? numberFormat.format(state.cubetas) : '—';
    byId('tree-height').textContent = isMotor ? numberFormat.format(state.alturaAvl) : '—';
    byId('total-adds').textContent = numberFormat.format(state.altas);
    byId('total-deletes').textContent = numberFormat.format(state.bajas);
    byId('file-size').textContent = state.bytes < 1048576 ? numberFormat.format(Math.round(state.bytes / 102.4)/10) + ' KiB' : (state.bytes / 1048576).toFixed(2) + ' MiB';
    byId('last-update').textContent = (isMotor?'SQL Server · ':storageAvailable?'Guardado local · ':'Memoria temporal · ') + new Date().toLocaleTimeString('es-PE');
    connectionStatus(true);
  } catch (error) {
    if (error.name !== 'AbortError' && statusRequest === controller) connectionStatus(false);
  } finally {
    if (statusRequest === controller) statusRequest = null;
  }
}

function setResultState(state, summary, title = '', description = '') {
  results.dataset.state = state;
  byId('result-summary').textContent = summary;
  byId('result-table').hidden = state !== 'success';
  byId('export-results').hidden = state !== 'success';
  byId('result-badges').hidden = state !== 'success' && state !== 'empty';
  byId('result-empty').hidden = !title;
  byId('empty-title').textContent = title;
  byId('empty-description').textContent = description;
  byId('pagination').hidden = true;
  if (state !== 'success') byId('result-body').replaceChildren();
}

function idleResults() {
  setResultState('idle', 'Esperando una consulta', 'Busca una identidad',
    'Ingresa un DNI, un apellido o un nombre.');
}

function resetSearch() {
  searchRequest?.abort();
  searchRequest = null;
  currentSearch = null;
  idleResults();
}

function setMode(mode, focus = false) {
  if (mode !== searchForm.dataset.mode) resetSearch();
  searchForm.dataset.mode = mode;
  for (const tab of tabs) {
    const active = tab.dataset.mode === mode;
    tab.setAttribute('aria-selected', String(active));
    tab.tabIndex = active ? 0 : -1;
    if (active) {
      searchPanel.setAttribute('aria-labelledby', tab.id);
      if (focus) tab.focus();
    }
  }
  byId('search-dni-field').hidden = mode === 'nombres';
  dniInput.disabled = mode === 'nombres';
  dniInput.required = mode !== 'nombres';
  for (const label of searchForm.querySelectorAll('[data-name-field]')) {
    label.hidden = mode === 'dni';
    label.querySelector('input, select').disabled = mode === 'dni';
  }
  clearFormError(searchForm, 'search-error');
}

function clearFormError(form, errorId) {
  setMessage(errorId);
  for (const field of form.querySelectorAll('[aria-invalid="true"]')) {
    field.removeAttribute('aria-invalid');
    if (field.getAttribute('aria-errormessage') === errorId) field.removeAttribute('aria-errormessage');
  }
}

function fieldError(input, errorId, message) {
  setMessage(errorId, message);
  input.setAttribute('aria-invalid', 'true');
  input.setAttribute('aria-errormessage', errorId);
  input.focus();
}

function fields(form) {
  const values = new URLSearchParams();
  for (const [key, value] of new FormData(form)) {
    if (value.trim()) values.set(key, value.trim());
  }
  return values;
}

function validDni(value) {
  return /^[0-9]{8}$/.test(value ?? '');
}

function submitSearch() {
  clearFormError(searchForm, 'search-error');
  const values = fields(searchForm);
  if (!dniInput.disabled && !validDni(values.get('dni'))) {
    if (searchRequest) resetSearch();
    fieldError(dniInput, 'search-error', 'Ingresa un DNI de ocho dígitos.');
    return;
  }
  if (!surnamesInput.disabled && !values.has('apellidos') && !values.has('nombres')) {
    if (searchRequest) resetSearch();
    const message = searchForm.dataset.mode === 'combinada' ?
      'Añade apellidos o nombres al DNI.' : 'Ingresa apellidos o nombres para buscar.';
    fieldError(surnamesInput, 'search-error', message);
    return;
  }
  executeSearch(values);
}

async function executeSearch(values, page = 0, cursors = [null], focusResults = false) {
  searchRequest?.abort();
  const controller = new AbortController();
  searchRequest = controller;
  currentSearch = {values, page, cursors, data: null};

  const params = new URLSearchParams(values);
  if (cursors[page]) params.set('despues', cursors[page]);
  clearFormError(searchForm, 'search-error');
  setResultState('loading', 'Consultando el motor…', 'Consultando el motor');

  try {
    const data = await api('/api/buscar?' + params, {signal: controller.signal});
    if (searchRequest !== controller) return;
    currentSearch.data = data;
    renderResults(data, page);
    connectionStatus(true);
  } catch (error) {
    if (error.name === 'AbortError' || searchRequest !== controller) return;
    if (page > 0 && error.status === 400) {
      executeSearch(values, 0, [null], focusResults);
      return;
    }
    setResultState('error', 'Consulta sin completar', 'No se pudo consultar', 'Vuelve a ejecutar la búsqueda.');
    setMessage('search-error', error.message);
    if (error.status === 0 || error.status === 503) connectionStatus(false);
  } finally {
    if (searchRequest === controller) {
      searchRequest = null;
      if (focusResults && !showingRecords) focusSection(results);
    }
  }
}

function initials(value) {
  return value.trim().split(/\s+/).slice(0, 2).map((word) => [...word][0]).join('').toUpperCase();
}

function recordRow(record) {
  const row = document.createElement('tr');
  const dni = row.insertCell();
  const surnames = row.insertCell();
  const names = row.insertCell();
  const actions = row.insertCell();

  const code = document.createElement('span');
  code.className = 'dni mono';
  code.textContent = record.dni;
  dni.append(code);

  const surname = document.createElement('span');
  surname.className = 'result-name';
  const avatar = document.createElement('span');
  avatar.className = 'avatar tone-' + Number(record.dni.at(-1)) % 4;
  avatar.textContent = initials(record.apellidos);
  avatar.setAttribute('aria-hidden', 'true');
  surname.append(avatar, record.apellidos);
  surnames.append(surname);
  names.textContent = record.nombres;

  const open = document.createElement('button');
  open.type = 'button';
  open.className = 'link-button';
  open.textContent = 'Ver ficha ›';
  open.setAttribute('aria-label', 'Ver ficha de ' + record.nombres + ' ' + record.apellidos + ', DNI ' + record.dni);
  open.addEventListener('click', () => showRecord(record, open));
  actions.append(open);
  return row;
}

function renderResults(data, page) {
  const rows = data.registros;
  const onMultiplePages = data.hayMas || page > 0;
  if (rows.length) {
    const summary = rows.length === 1 ? '1 registro' : numberFormat.format(rows.length) + ' registros';
    const qualifier = rows.length === 1 ? ' encontrado' : ' encontrados';
    setResultState('success', summary + (onMultiplePages ? ' en esta página' : qualifier));
    byId('result-body').replaceChildren(...rows.map(recordRow));
  } else {
    setResultState('empty', 'Sin registros encontrados', 'Sin coincidencias',
      'Revisa los datos o cambia el tipo de coincidencia.');
  }
  byId('result-index').textContent = data.indice;
  const microseconds = data.totalNs < 1e6;
  const duration = data.totalNs / (microseconds ? 1e3 : 1e6);
  byId('result-time').textContent =
    duration.toLocaleString('es-PE', {maximumFractionDigits: microseconds ? 1 : 2}) +
    (microseconds ? ' µs' : ' ms');
  byId('pagination').hidden = !onMultiplePages;
  byId('page-label').textContent = 'Página ' + numberFormat.format(page + 1);
  previous.disabled = page === 0;
  next.disabled = !data.hayMas;
}

function focusSection(section, scroll = true) {
  const target = section.querySelector('h2[tabindex="-1"]') || section;
  if (target.tabIndex !== -1 || !target.hasAttribute('tabindex')) target.tabIndex = -1;
  if (scroll) section.scrollIntoView({block: 'start', behavior: reducedMotion.matches ? 'instant' : 'smooth'});
  target.focus({preventScroll: true});
}

function applyExample(type, value) {
  setMode(type === 'dni' ? 'dni' : 'nombres');
  dniInput.value = type === 'dni' ? value : '';
  surnamesInput.value = type === 'apellidos' ? value : '';
  namesInput.value = type === 'nombres' ? value : '';
  matchInput.value = 'prefijo';
  submitSearch();
}

function visibleSearchNeedsRefresh() {
  if (!currentSearch) return;
  executeSearch(currentSearch.values);
}

function navigate(focusCreate = false) {
  showingRecords = false;
  if (focusCreate) { byId('registros').scrollIntoView({behavior: reducedMotion.matches?'instant':'smooth'}); byId('create-dni').focus({preventScroll:true}); }
}

function notify(message) {
  const toast = byId('toast');
  clearTimeout(toastTimer);
  toast.hidden = false;
  toast.textContent = message;
  toastTimer = setTimeout(() => { toast.hidden = true; }, 6500);
}

function resetDeletePrompt() {
  confirmingDelete = false;
  byId('delete-prompt').hidden = true;
  cancelDelete.textContent = 'Cerrar';
  confirmDelete.textContent = 'Dar de baja';
  setMessage('delete-error');
}

function showRecord(record, trigger) {
  selectedRecord = record;
  dialogTrigger = trigger;
  byId('record-avatar').textContent = initials(record.apellidos);
  byId('record-dni').textContent = record.dni;
  byId('record-surnames').textContent = record.apellidos;
  byId('record-names').textContent = record.nombres;
  resetDeletePrompt();
  if (!dialog.open) dialog.showModal();
}

function busyForm(form, busy) {
  form.querySelector('button[type="submit"]').disabled = busy;
  for (const input of form.querySelectorAll('input')) input.readOnly = busy;
  if (busy) form.setAttribute('aria-busy', 'true');
  else form.removeAttribute('aria-busy');
}

for (const [form, errorId] of [[searchForm, 'search-error'], [createForm, 'create-error'], [lookupForm, 'lookup-error']]) {
  form.noValidate = true;
  form.addEventListener('input', () => clearFormError(form, errorId));
}

tabs.forEach((tab, index) => {
  tab.addEventListener('click', () => setMode(tab.dataset.mode));
  tab.addEventListener('keydown', (event) => {
    const target = {
      ArrowLeft: (index + tabs.length - 1) % tabs.length,
      ArrowRight: (index + 1) % tabs.length,
      Home: 0,
      End: tabs.length - 1
    }[event.key];
    if (target === undefined) return;
    event.preventDefault();
    setMode(tabs[target].dataset.mode, true);
  });
});

searchForm.addEventListener('submit', (event) => {
  event.preventDefault();
  submitSearch();
});

for (const button of document.querySelectorAll('[data-example]:not(#story-sample)')) {
  button.addEventListener('click', () => applyExample(button.dataset.example, button.dataset.value ?? button.textContent.trim()));
}
for (const link of document.querySelectorAll('a[href="#buscador"]')) {
  link.addEventListener('click', () => {
    if (link.id === 'story-sample') applyExample('dni', link.dataset.value ?? '23581406');
    requestAnimationFrame(() => {
      if (location.hash === '#buscador') focusSection(byId('buscador'), false);
    });
  });
}

previous.addEventListener('click', () => {
  if (currentSearch?.data && currentSearch.page > 0) {
    executeSearch(currentSearch.values, currentSearch.page - 1, currentSearch.cursors, true);
  }
});
next.addEventListener('click', () => {
  if (!currentSearch?.data?.hayMas) return;
  const {values, page, cursors, data} = currentSearch;
  executeSearch(values, page + 1, [...cursors.slice(0, page + 1), data.registros.at(-1).dni], true);
});

createForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (createForm.hasAttribute('aria-busy')) return;
  clearFormError(createForm, 'create-error');
  const values = fields(createForm);
  if (!validDni(values.get('dni'))) {
    fieldError(createForm.elements.dni, 'create-error', 'Ingresa un DNI de ocho dígitos.');
    return;
  }
  for (const name of ['apellidos', 'nombres']) {
    if (!values.has(name)) {
      fieldError(createForm.elements[name], 'create-error', 'Ingresa ' + name + ' para guardar el registro.');
      return;
    }
  }

  busyForm(createForm, true);
  try {
    const created = await api('/api/registros', {method: 'POST', body: values});
    createForm.reset();
    notify('Registro guardado · DNI ' + created.dni);
    visibleSearchNeedsRefresh();
    updateStatus();
  } catch (error) {
    if (error.status === 409) fieldError(createForm.elements.dni, 'create-error', error.message);
    else setMessage('create-error', error.message);
    if (error.status === 0 || error.status === 503) connectionStatus(false);
  } finally {
    busyForm(createForm, false);
  }
});

lookupForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (lookupForm.hasAttribute('aria-busy')) return;
  clearFormError(lookupForm, 'lookup-error');
  const values = fields(lookupForm);
  if (!validDni(values.get('dni'))) {
    fieldError(lookupForm.elements.dni, 'lookup-error', 'Ingresa un DNI de ocho dígitos.');
    return;
  }

  const trigger = event.submitter || lookupForm.querySelector('button[type="submit"]');
  busyForm(lookupForm, true);
  let record;
  try {
    const data = await api('/api/buscar?' + values);
    [record] = data.registros;
    connectionStatus(true);
    if (!record) setMessage('lookup-error', 'No hay un registro activo con ese DNI.');
  } catch (error) {
    setMessage('lookup-error', error.message);
    if (error.status === 0 || error.status === 503) connectionStatus(false);
  } finally {
    busyForm(lookupForm, false);
  }
  if (record && values.get('dni') === lookupForm.elements.dni.value.trim()) showRecord(record, trigger);
});

dismissDialog.addEventListener('click', () => dialog.close());
dialog.addEventListener('cancel', (event) => {
  if (submittingDelete) event.preventDefault();
});
dialog.addEventListener('close', () => {
  if (dialogTrigger?.isConnected) dialogTrigger.focus({preventScroll: true});
  dialogTrigger = null;
  selectedRecord = null;
});
cancelDelete.addEventListener('click', () => {
  if (!confirmingDelete) dialog.close();
  else {
    resetDeletePrompt();
    confirmDelete.focus();
  }
});
confirmDelete.addEventListener('click', async () => {
  if (!confirmingDelete) {
    confirmingDelete = true;
    byId('delete-prompt').hidden = false;
    cancelDelete.textContent = 'Cancelar';
    confirmDelete.textContent = 'Confirmar baja';
    cancelDelete.focus();
    return;
  }

  const dni = selectedRecord.dni;
  const openedFromResults = results.contains(dialogTrigger);
  submittingDelete = true;
  for (const button of [confirmDelete, cancelDelete, dismissDialog]) button.disabled = true;
  dialog.setAttribute('aria-busy', 'true');
  setMessage('delete-error');

  try {
    await api('/api/registros?' + new URLSearchParams({dni}), {method: 'DELETE'});
    dialog.close();
    if (openedFromResults) focusSection(results, false);
    notify('Baja aplicada · DNI ' + dni);
    visibleSearchNeedsRefresh();
    updateStatus();
  } catch (error) {
    setMessage('delete-error', error.message);
    if (error.status === 0 || error.status === 503) connectionStatus(false);
  } finally {
    submittingDelete = false;
    dialog.removeAttribute('aria-busy');
    for (const button of [confirmDelete, cancelDelete, dismissDialog]) button.disabled = false;
    if (dialog.open) confirmDelete.focus();
  }
});

byId('new-record').addEventListener('click', (event) => {
  event.preventDefault();
  location.hash = 'registros';
  navigate(true);
});
window.addEventListener('hashchange', () => navigate());
window.addEventListener('online', updateStatus);
document.addEventListener('visibilitychange', () => {
  if (!document.hidden) updateStatus();
});
setMode(searchForm.dataset.mode);
idleResults();
navigate();
updateStatus();

byId('refresh-status').addEventListener('click', updateStatus);
byId('export-results').addEventListener('click', () => {
  const rows = currentSearch?.data?.registros;
  if (!rows?.length) return;
  // Evitar que los campos sean interpretados como fórmulas al abrir el CSV.
  const cell = (v) => '"' + (/^[=+@\-\t\r]/.test(String(v)) ? "'" : '') + String(v).replaceAll('"', '""') + '"';
  const csv = '\uFEFFdni,apellidos,nombres\r\n' + rows.map(r => [r.dni,r.apellidos,r.nombres].map(cell).join(',')).join('\r\n');
  const url = URL.createObjectURL(new Blob([csv], {type:'text/csv;charset=utf-8'}));
  const a = document.createElement('a'); a.href=url; a.download='identidades_pagina_'+(currentSearch.page+1)+'.csv'; a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
});


// One-page scroll navigation, reduced-motion aware.
const chapterAnchors=['recorrido','arquitectura','buscador','registros','evidencia','equipo'];
const chapterEls=chapterAnchors.map(byId);
const navLinks=[...document.querySelectorAll('.main-nav a,.chapter-rail a')];
let scrollQueued=false;
function scrollFrame(){
 scrollQueued=false;
 const max=document.documentElement.scrollHeight-innerHeight;
 byId('scroll-bar').style.width=(max>0?Math.min(100,100*scrollY/max):0)+'%';
 let active=chapterEls[0];
 for(const el of chapterEls) if(el.getBoundingClientRect().top<=innerHeight*.38) active=el;
 for(const link of navLinks) {if(link.hash==='#'+active.id)link.setAttribute('aria-current','location');else link.removeAttribute('aria-current');}
}
function queueScroll(){if(!scrollQueued){scrollQueued=true;requestAnimationFrame(scrollFrame);}}
addEventListener('scroll',queueScroll,{passive:true});addEventListener('resize',queueScroll);queueScroll();
if(!reducedMotion.matches && 'IntersectionObserver' in window){
 const observer=new IntersectionObserver(entries=>{for(const entry of entries) if(entry.isIntersecting){entry.target.classList.add('arrived');observer.unobserve(entry.target);}}, {threshold:.12});
 document.querySelectorAll('.chapter').forEach(el=>observer.observe(el));
}
for(const a of document.querySelectorAll('[data-route]'))a.addEventListener('click',()=>setMode(a.dataset.route));
