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
