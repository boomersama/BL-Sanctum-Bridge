// The plugin's page in Sanctum. The mod keeps what it sent in this plugin's storage:
//   sent              { [pawn]: { card, name, colony, at } }
//   marks:<card>      hashes of what was sent, to tell your edits from the game's news
// Names come from the game and its mods, so they only ever go in as text (h and fill do that).

import { $, h, fill, errorText, statusLine } from '/ext-ui.js';

const { storage } = window.sanctum;
const EVERY = 5000;
const SURE = 6000;
/** A double-click asks, but doesn't answer. */
const DOUBLE = 500;

const say = statusLine($('status'));
const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });
let shown;
/** Whether the last look at the list failed. */
let lost = false;

const isObject = (v) => typeof v === 'object' && v !== null && !Array.isArray(v);
const read = async () => {
	const sent = await storage.get('sent');
	return isObject(sent) ? sent : {};
};

async function unlink(pawn) {
	// Read again: the game may have sent someone since the list was drawn.
	const { [pawn]: gone, ...rest } = await read();
	if (!gone) return;
	await storage.set('sent', rest);
	await storage.set(`marks:${gone.card}`, null);
}

const buttons = () => [...$('people').querySelectorAll('button')];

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
		class: 'btn',
		dataset: { pawn },
		// Holding a key down would answer the question too, and go on with the next person.
		onkeydown: (e) => e.repeat && /^(Enter| )$/.test(e.key) && e.preventDefault(),
		onclick: async () => {
			if (!asked) return ask(true);
			if (busy || performance.now() - asked < DOUBLE) return;
			busy = true;
			try {
				await unlink(pawn);
				await refresh();
				say(`Unlinked ${name}`);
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

function person([pawn, { name, colony, at }]) {
	const when = Number.isFinite(at) ? date.format(at) : '';
	return h(
		'li',
		null,
		h(
			'div',
			{ class: 'who' },
			h('b', null, String(name)),
			h('span', null, [colony, when].filter(Boolean).join(' · '))
		),
		unlinkButton(pawn, String(name))
	);
}

async function refresh() {
	const sent = await read();
	const now = JSON.stringify(sent);
	if (now === shown) return;
	shown = now;
	const people = Object.entries(sent)
		.filter(([, p]) => isObject(p))
		.sort(([, a], [, b]) => b.at - a.at);
	const at = buttons().indexOf(document.activeElement);
	const pawn = document.activeElement?.dataset.pawn;
	fill($('people'), people.map(person));
	$('count').textContent = people.length || '';
	$('empty').hidden = people.length > 0;
	$('about').hidden = people.length === 0;
	if (at < 0) return;
	// The list is new, so the keyboard goes on from the same person, or the one who took their place.
	const all = buttons();
	(all.find((b) => b.dataset.pawn === pawn) ?? all[at] ?? all.at(-1) ?? $('sent')).focus({
		preventScroll: true
	});
}

async function look() {
	if (document.visibilityState !== 'visible') return;
	try {
		await refresh();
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

look();
document.addEventListener('visibilitychange', look);
setInterval(look, EVERY);
