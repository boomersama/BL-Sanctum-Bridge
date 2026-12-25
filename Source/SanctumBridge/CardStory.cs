namespace SanctumBridge
{
	/// <summary>
	/// The card's own context template in Sanctum. On its own, a chat only has the description,
	/// personality and scenario of a card, so this lists its fields for the model. It works on
	/// the card as it is, so edits, new fields and updates all show, and what is in a field is
	/// only ever text. It is the same for everyone. Sanctum's Emotions plugin gives a card a
	/// field "mood" while a chat runs. That one is only for its macro.
	/// </summary>
	internal static class CardStory
	{
		public const string Template = """
			{#- [BL] Sanctum Bridge: tells the model every filled field of the card once. A field you use in the description, personality or scenario isn't repeated. Records and Lovin' fields only go where you put them. -#}
			{%- macro plain(value) -%}
			{%- if value is mapping -%}{{ value | tojson if value else '' }}
			{%- elif value is iterable and value is not string -%}{{ value | join(', ') }}
			{%- elif value is number or value is boolean or value -%}{{ value | string }}
			{%- endif -%}
			{%- endmacro -%}
			{%- macro line(title, value) -%}
			{%- set lines = namespace(list=[]) -%}
			{%- for one in plain(value).split('\n') if one | trim -%}{%- set lines.list = lines.list + [one] -%}{%- endfor -%}
			{%- if lines.list -%}
			{{ '\n' ~ title ~ (':\n- ' if lines.list | length > 1 else ': ') ~ lines.list | join('\n- ') }}
			{%- endif -%}
			{%- endmacro -%}
			{%- macro used(there, value, sent) -%}{{ 'yes' if there and (plain(value) | lower in sent or '{' ~ '{' in plain(value)) }}{%- endmacro -%}
			{%- macro about(name, card, macros, sent, own_texts) -%}
			{%- set sanctum = card.extensions.sanctum or {} -%}
			{%- set own = sanctum.fields or {} -%}
			{%- set custom = sanctum.custom_fields if sanctum.custom_fields is iterable and sanctum.custom_fields is not string else [] -%}
			{%- set texts = own_texts | join(' ') | lower | replace(' ', '') | replace('|', '}') -%}
			{%- set skills = namespace(list=[]) -%}
			{{ '\n\nAbout ' ~ name ~ ':' }}
			{%- if card.name != name -%}{{ line('Full name', card.name) }}{%- endif -%}
			{%- for key in ['age', 'sex', 'pronouns', 'race', 'height', 'weight', 'appearance', 'temperament', 'speech', 'likes', 'dislikes'] -%}
			{%- set value = own[key] -%}
			{%- if key == 'pronouns' and value -%}{%- set value = value.subjective and value.values() | join('/') -%}{%- endif -%}
			{%- if not used(macros ~ key ~ '}' in texts, value, sent) -%}{{ line(key | capitalize, value) }}{%- endif -%}
			{%- endfor -%}
			{%- for field in custom if field.key is string and field.title is string and field.title != 'mood' and not used(macros ~ field.key ~ '}' in texts, field.value, sent) -%}
			{%- if field.key.endswith('_skill') and field.value is number -%}
			{%- set skills.list = skills.list + [field.title | replace(' skill', '') ~ ' ' ~ field.value] -%}
			{%- elif not field.key.startswith('records_') and not field.key.startswith('lovin_') -%}
			{{ line(field.title or field.key, field.value) }}
			{%- endif -%}
			{%- endfor -%}
			{{ line('Skills (0 to 20)', skills.list) }}
			{%- endmacro -%}
			{%- set story = namespace(text='\n\n' ~ original ~ '\n\n') -%}
			{%- for who in others if who.card.extensions.sanctum_bridge and not who.description and not who.personality -%}
			{%- set story.text = story.text | replace('\n\nAbout ' ~ who.name ~ ':\n\n', '\n\n') -%}
			{%- endfor -%}
			{{ story.text ~ '' }}
			{%- for who in [{'name': char, 'card': char_card, 'description': description, 'personality': personality ~ ' ' ~ scenario, 'scenario': char_card.scenario}] + others + [{'name': user, 'card': user_card, 'description': persona, 'personality': '', 'talks_to': char}] if who.card and who.card.extensions.sanctum_bridge -%}
			{{ about(who.name, who.card, 'user:' ~ ':' if who.talks_to else 'char:' ~ ':', (who.description ~ ' ' ~ who.personality) | lower, [who.card.description, '' if who.talks_to else who.card.personality, who.scenario or '']) | replace('{' ~ '{char}' ~ '}', who.talks_to or who.name) | replace('{' ~ '{user}' ~ '}', user) }}
			{%- endfor -%}
			""";
	}
}
