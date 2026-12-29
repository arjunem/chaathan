// Made-up data for the tests and the local preview.
import { FakeNotion } from './fake-notion.js';
import { to } from '../src/notion.js';

export const TABLES = ['Chaathan Projects', 'Chaathan Time Log', 'Chaathan Courses', 'Chaathan Lessons', 'Chaathan Learning Log', 'Chaathan Notes'];

export function sample(today) {
  const f = new FakeNotion(TABLES);
  const project = (name, kind, color, hours, status, spent) => {
    const p = f.add('Chaathan Projects', { Name: to.title(name), Kind: to.select(kind), Color: to.text(color), 'Weekly hours': to.number(hours), Status: to.select(status), Device: to.text('pc1') });
    if (spent) f.add('Chaathan Time Log', { Date: to.day(today), Minutes: to.number(spent), Project: to.relation(p.id), Device: to.text('pc1') });
    return p;
  };
  project('Client portal', 'Work', '#5B8DEF', 20, 'Active', 420);
  project('API migration', 'Work', '#F5C04A', 10, 'Active', 180);
  project('Chaathan', 'Personal', '#4FC3B5', 6, 'Active', 90);
  project('Photo archive', 'Personal', '#FF6B9A', 2, 'Paused', 0);
  project('Old website', 'Work', '#B48CFF', 0, 'Done', 0);
  const course = (name, mono, color, spent, sections) => {
    const c = f.add('Chaathan Courses', { Title: to.title(name), 'Short name': to.text(name), Monogram: to.text(mono), Color: to.text(color), Status: to.select('Active') });
    let order = 0;
    for (const [section, done, titles] of sections)
      titles.forEach((t, i) => f.add('Chaathan Lessons', { Lesson: to.title(t), Section: to.text(section), Order: to.number(++order), Status: to.select(i < done ? 'Done' : 'To do'), Course: to.relation(c.id) }));
    f.add('Chaathan Learning Log', { Date: to.day(today), Minutes: to.number(spent), Course: to.relation(c.id), Device: to.text('pc1'), Source: to.select('App') });
  };
  course('System design', 'SD', '#FF8A3D', 60, [['Foundations', 4, ['Load and capacity', 'Caching', 'Queues', 'Consistent hashing']], ['Case studies', 1, ['URL shortener', 'News feed', 'Chat service', 'File storage']]]);
  course('Azure fundamentals', 'AZ', '#4FC3B5', 30, [['Core services', 2, ['Regions and zones', 'Compute options', 'Storage tiers']], ['Security', 0, ['Identity', 'Network rules', 'Key vaults']]]);
  course('Spanish A2', 'ES', '#B48CFF', 25, [['Past tense', 1, ['Regular verbs', 'Irregular verbs', 'Telling a story']]]);
  f.add('Chaathan Notes', { Day: to.title(today + ' · PC'), Date: to.day(today), Device: to.text('pc1') },
    [{ text: 'Ask about the staging login' }, { text: 'Compare hosting costs' }, { text: 'Renew the domain name' }, { text: 'Send the weekly summary', done: true }]);
  return f;
}
