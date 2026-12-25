// The plugin's page in Sanctum. The mod keeps what it sent in this plugin's storage:
//   sent              { [pawn]: { card, kind, id, copies, was, book, log, name, colony, at } }
//                       kind    "characters" (also when it's missing) or "personas"
//                       copies  ids of cards made from it, of the other kind
//                       was     id of the card that was deleted while its copies went on
//                       book    id of the lorebook
//                       log     { count, latest: [title] }, or null: the book was deleted in Sanctum
//   marks:<card>      hashes of what was sent, to tell your edits from the game's news
// Names come from the game and its mods, so they only ever go in as text (h and fill do that).

import { $, h, fill, count, errorText, statusLine } from '/ext-ui.js';

const { storage } = window.sanctum;
const EVERY = 5000;
const SURE = 6000;
/** A double-click asks, but doesn't answer. */
const DOUBLE = 500;
/** From this many people on, there is a box to find them. */
const MANY = 8;

const say = statusLine($('status'), 4000);
const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });
const ago = new Intl.RelativeTimeFormat(undefined, { numeric: 'auto' });
let shown;
let sent = {};
/** Whose latest events are open. */
const open = new Set();
/** Whether the last look at the list failed. */
let lost = false;

const isObject = (v) => typeof v === 'object' && v !== null && !Array.isArray(v);
const texts = (v) => (Array.isArray(v) ? v.filter((t) => typeof t === 'string') : []);
const read = async () => {
	const now = await storage.get('sent');
	return isObject(now) ? now : {};
};

// ---------- changes ----------

// These read again first: the game may have sent someone since the list was drawn.

async function unlink(pawn) {
	const { [pawn]: gone, ...rest } = await read();
	if (!gone) return;
	await storage.set('sent', rest);
	for (const card of [...texts([gone.card, gone.was]), ...texts(gone.copies)]) await storage.set(`marks:${card}`, null);
}

async function newLog(pawn) {
	const now = await read();
	if (!now[pawn]) return;
	const { book, ...rest } = now[pawn];
	await storage.set('sent', { ...now, [pawn]: rest });
}

// ---------- the list ----------

/** "2 hours ago", "yesterday". */
function since(at) {
	const minutes = Math.round((at - Date.now()) / 60000);
	if (minutes > -60) return ago.format(Math.min(0, minutes), 'minute');
	if (minutes > -24 * 60) return ago.format(Math.round(minutes / 60), 'hour');
	return ago.format(Math.round(minutes / 60 / 24), 'day');
}

const tell = (time) => (time.textContent = since(Number(time.dataset.at)));

function when(at) {
	if (!Number.isFinite(at) || Math.abs(at) > 8.64e15) return null;
	const time = h('time', { dataset: { at }, title: date.format(at) });
	tell(time);
	return [' · ', time];
}

/** Asks once more on the button itself, and forgets the question after a moment. */
function unlinkButton(pawn, name) {
	let asked = 0;
	let timer;
	let busy = false;
	const ask = (on) => {
		clearTimeout(timer);
		asked = on ? performance.now() : 0;
		if (on) timer = setTimeout(ask, SURE, false);
		button.textContent = on ? 'Really?' : 'Unlink';
		button.setAttribute('aria-label', on ? `Really unlink ${name}?` : `Unlink ${name}`);
		button.classList.toggle('danger', on);
	};
	const button = h('button', {
		type: 'button',
		class: 'btn unlink',
		title: 'Their cards and log stay in Sanctum. The next time you send them, they get new ones.',
		dataset: { pawn, does: 'unlink' },
		// Holding a key down would answer the question too, and go on with the next person.
		onkeydown: (e) => e.repeat && /^(Enter| )$/.test(e.key) && e.preventDefault(),
		onclick: async () => {
			if (!asked) return ask(true);
			if (busy || performance.now() - asked < DOUBLE) return;
			busy = true;
			try {
				await unlink(pawn);
				await refresh();
				say(`Unlinked ${name}. Their cards and log stay in Sanctum.`);
			} catch (e) {
				say(errorText(e), true);
			}
			busy = false;
			ask(false);
		}
	});
	ask(false);
	return button;
}

function newLogButton(pawn, name) {
	return h(
		'button',
		{
			type: 'button',
			class: 'btn',
			dataset: { pawn, does: 'log' },
			onclick: async () => {
				try {
					await newLog(pawn);
					await refresh();
					say(`${name} gets a new log with the next update.`);
				} catch (e) {
					say(errorText(e), true);
				}
			}
		},
		'Start a new log'
	);
}

function logOf(pawn, name, { book, log }) {
	if (isObject(log) && log.count > 0) {
		const latest = texts(log.latest);
		return h(
			'details',
			{
				class: 'log',
				open: open.has(pawn),
				ontoggle: (e) => (e.target.open ? open.add(pawn) : open.delete(pawn))
			},
			h(
				'summary',
				{ dataset: { pawn, does: 'latest' } },
				count(log.count, 'log entry', 'log entries')
			),
			h(
				'ul',
				null,
				latest.map((text) => h('li', null, text))
			)
		);
	}
	if (book && log === null)
		return h(
			'div',
			{ class: 'gone' },
			h('span', null, 'You deleted this log.'),
			newLogButton(pawn, name)
		);
	return h('p', { class: 'none' }, 'No log yet. It comes with an update from the game.');
}

function person([pawn, about]) {
	const name = String(about.name ?? '');
	const persona = about.kind === 'personas';
	const both = texts(about.copies).length > 0;
	return h(
		'li',
		null,
		h(
			'div',
			{ class: 'top' },
			h(
				'div',
				{ class: 'who' },
				h('b', null, name),
				h(
					'span',
					null,
					both ? 'Character and persona' : persona ? 'Persona' : 'Character',
					when(about.at)
				)
			),
			unlinkButton(pawn, name)
		),
		logOf(pawn, name, about)
	);
}

function draw() {
	const all = Object.entries(sent)
		.filter(([, p]) => isObject(p))
		.sort(([, a], [, b]) => b.at - a.at);
	$('find').hidden = all.length < MANY && !$('find').value;
	const words = $('find').value.toLowerCase().split(/\s+/).filter(Boolean);
	const people = all.filter(([, p]) => {
		const text = [p.name, p.colony, ...texts(p.log?.latest)].join('\n').toLowerCase();
		return words.every((w) => text.includes(w));
	});
	const colonies = new Map();
	for (const one of people) {
		const colony = String(one[1].colony || 'No colony');
		colonies.set(colony, [...(colonies.get(colony) ?? []), one]);
	}

	const active = document.activeElement;
	const { pawn, does } = active?.dataset ?? {};
	const at = [...document.querySelectorAll('.unlink')].findIndex((b) => b.dataset.pawn === pawn);
	fill(
		$('people'),
		[...colonies].map(([colony, group]) =>
			h('section', null, h('h3', null, colony), h('ul', { class: 'people' }, group.map(person)))
		)
	);
	$('count').textContent = all.length || '';
	$('empty').hidden = people.length > 0;
	$('empty').textContent = all.length
		? 'Nobody like that.'
		: 'Nobody yet. They show up here once you send them.';
	if (!pawn) return;
	// The list is new, so the keyboard goes on from the same person, or the one who took their place.
	const same = [...document.querySelectorAll('[data-pawn]')].filter((b) => b.dataset.pawn === pawn);
	const left = [...document.querySelectorAll('.unlink')];
	(same.find((b) => b.dataset.does === does) ?? same[0] ?? left[at] ?? left.at(-1) ?? $('sent')).focus(
		{ preventScroll: true }
	);
}

async function refresh() {
	const now = await read();
	const text = JSON.stringify(now);
	if (text === shown) return;
	// Until someone is there, the steps are what the page is for.
	if (shown === undefined) $('setup').open = !Object.values(now).some(isObject);
	shown = text;
	sent = now;
	draw();
}

async function look() {
	// The list can change places, and "Really?" has to stay with whoever it is about.
	if (document.visibilityState !== 'visible' || document.querySelector('.unlink.danger')) return;
	try {
		await refresh();
		document.querySelectorAll('time').forEach(tell);
		if (lost) say('');
		lost = false;
	} catch (e) {
		if (!lost) say(errorText(e), true);
		lost = true;
	}
}

// The mod knows Sanctum's usual port. Any other has to go in its settings.
if (/^(localhost|127\.0\.0\.1)$/.test(location.hostname) && location.port !== '3033') {
	const port = location.port || '80';
	fill($('port'), 'In the mod’s settings, set Sanctum’s port to ', h('b', null, port), '.');
	$('port').hidden = false;
}

$('find').addEventListener('input', draw);
look();
document.addEventListener('visibilitychange', look);
setInterval(look, EVERY);
