import test from 'node:test';
import assert from 'node:assert/strict';
import { ejemploPalma, moverFecha, periodo, tonosPorPersona } from './src/almanaque.ts';

test('La semana de Año Nuevo va de lunes a domingo', () => {
  const semana = periodo('2027-01-01', 'semana');
  assert.equal(semana.desde, '2026-12-28');
  assert.equal(semana.hasta, '2027-01-03');
  assert.equal(semana.dias.length, 7);
  assert.equal(semana.dias.filter(d => d.fin).length, 2);
  assert.equal(moverFecha('2027-01-01', 'semana', -1), '2026-12-25');
});

test('El mes completa las semanas sin incluir días adyacentes en el resumen', () => {
  const mayo = periodo('2027-05-15', 'mes');
  assert.equal(mayo.desde, '2027-05-01');
  assert.equal(mayo.hasta, '2027-05-31');
  assert.equal(mayo.dias.length, 42);
  assert.equal(mayo.dias[0].f, '2027-04-26');
  assert.equal(mayo.dias.at(-1).f, '2027-06-06');
  assert.equal(mayo.dias.filter(d => !d.fuera).length, 31);
});

test('Pasar de enero a febrero conserva un día válido incluso en años bisiestos', () => {
  assert.equal(moverFecha('2027-01-31', 'mes', 1), '2027-02-28');
  assert.equal(moverFecha('2028-01-31', 'mes', 1), '2028-02-29');
});

test('Se asigna un color por persona independientemente del orden de las vacaciones', () => {
  const datos = ['ana', 'pablo', 'ana', 'clara', 'luis', 'marta', 'elena'].map(idEmpleado => ({ idEmpleado }));
  const tonos = tonosPorPersona(datos);
  assert.equal(tonos.size, 6);
  assert.equal(new Set(tonos.values()).size, 6);
  assert.deepEqual(tonosPorPersona(datos.reverse()), tonos);
  assert.ok(tonos.get('ana') >= 325 && tonos.get('ana') <= 350);
});

test('Dos identificadores con el mismo tono de partida se distinguen en el almanaque', () => {
  const tonos = tonosPorPersona([{ idEmpleado: 'empleado-40' }, { idEmpleado: 'empleado-107' }]);
  assert.notEqual(tonos.get('empleado-40'), tonos.get('empleado-107'));
});

test('En Palma solo coinciden Administración y Comercial el 10 y 11 de marzo', () => {
  const semana = periodo('2027-03-10', 'semana');
  const areas = semana.dias.map(({f}) => ejemploPalma
    .filter(v => v.desde <= f && f <= v.hasta)
    .map(v => v.departamento));
  assert.deepEqual(areas, [
    ['Comercial'], ['Comercial'], ['Administración', 'Comercial'], ['Administración', 'Comercial'],
    ['Administración'], ['Administración'], ['Administración']
  ]);
  assert.equal(new Set(tonosPorPersona(ejemploPalma).values()).size, 2);
});
