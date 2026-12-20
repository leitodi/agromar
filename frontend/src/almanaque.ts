export interface Vacacion {
  id: string;
  idEmpleado: string;
  nombreEmpleado: string;
  departamento: string;
  idSucursal: string;
  sucursal: string;
  desde: string;
  hasta: string;
  diasHabiles: number;
}
export interface Festivo { id: string; fecha: string; nombre: string; municipio?: string; }
export interface Almanaque { vacaciones: Vacacion[]; festivos: Festivo[]; }
export type Vista = 'semana' | 'mes';

export const ejemploPalma: Vacacion[] = [
  {
    id: 'ejemplo-ana', idEmpleado: 'ana', nombreEmpleado: 'Ana Vidal', departamento: 'Administración',
    idSucursal: 'palma', sucursal: 'Palma', desde: '2027-03-10', hasta: '2027-03-14', diasHabiles: 3
  },
  {
    id: 'ejemplo-diego', idEmpleado: 'diego-torres', nombreEmpleado: 'Diego Torres', departamento: 'Comercial',
    idSucursal: 'palma', sucursal: 'Palma', desde: '2027-03-08', hasta: '2027-03-11', diasHabiles: 4
  }
];

// El color parte del identificador. Separamos tonos cercanos antes de filtrar por sede o fecha.
export function tonosPorPersona(vacaciones: Vacacion[]) {
  const ids = [...new Set(vacaciones.map(v => v.idEmpleado))].sort();
  const tonos = new Map<string, number>();
  const separacion = Math.min(32, 175 / ids.length);
  for (const id of ids) {
    const base = Array.from(id).reduce((h,c) => (h * 127 + c.charCodeAt(0)) >>> 0, 0) % 360;
    let tono = base;
    const anteriores = [...tonos.values()];
    for (let i = 1; i <= ids.length * 2; i++) {
      if (anteriores.every(t => Math.min(Math.abs(t - tono), 360 - Math.abs(t - tono)) >= separacion)) break;
      tono = (base + i * 137.508) % 360;
    }
    tonos.set(id, tono);
  }
  return tonos;
}

export const fecha = (d: Date) => [d.getFullYear(), String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-');
export const fechaLocal = (d: string) => new Date(d+'T12:00:00');

function sumarDias(d: Date, dias: number) {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate() + dias, 12);
}

export function moverFecha(iso: string, vista: Vista, pasos: number) {
  const d = fechaLocal(iso);
  if (vista === 'semana') return fecha(sumarDias(d, pasos * 7));
  const ultimo = new Date(d.getFullYear(), d.getMonth() + pasos + 1, 0);
  ultimo.setDate(Math.min(d.getDate(), ultimo.getDate()));
  return fecha(ultimo);
}

export function periodo(iso: string, vista: Vista) {
  const d = fechaLocal(iso);
  const semana = vista === 'semana';
  const primero = semana ? d : new Date(d.getFullYear(), d.getMonth(), 1);
  const lunes = sumarDias(primero, -((primero.getDay() + 6) % 7));
  const ultimo = semana ? sumarDias(lunes, 6) : new Date(d.getFullYear(), d.getMonth() + 1, 0);
  const titulo = semana
    ? new Intl.DateTimeFormat('es-ES', {day:'numeric', month:'long', year:'numeric'}).formatRange(lunes, ultimo)
    : new Intl.DateTimeFormat('es-ES', {month:'long', year:'numeric'}).format(d);
  const cantidad = semana ? 7 : Math.ceil((ultimo.getDate() + (primero.getDay()+6)%7) / 7) * 7;
  return {
    titulo, desde: fecha(semana ? lunes : primero), hasta: fecha(ultimo),
    dias: Array.from({length:cantidad}, (_,i) => {
      const dia = sumarDias(lunes, i);
      return {
        f: fecha(dia), n: dia.getDate(), fin: i % 7 >= 5,
        fuera: !semana && dia.getMonth() !== d.getMonth(),
        etiqueta: dia.toLocaleDateString('es-ES', {dateStyle:'full'})
      };
    })
  };
}
